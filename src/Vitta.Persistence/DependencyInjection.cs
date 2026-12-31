using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Persistence.Context;
using Vitta.Application.Abstractions.Queries;
using Vitta.Persistence.Queries;
using Vitta.Persistence.Repositories;

namespace Vitta.Persistence;

public static class DependencyInjection
{
    /// <param name="contentRootPath">Base para caminhos relativos do SQLite (ex.: "Data Source=vitta.db").</param>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration, string contentRootPath)
    {
        var options = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddSingleton(options);

        var connectionString = configuration.GetConnectionString("Vitta")
            ?? throw new InvalidOperationException("ConnectionStrings:Vitta nao configurada.");

        switch (options.Provider)
        {
            case DatabaseProvider.Sqlite:
                var sqlite = ResolveSqlitePath(connectionString, contentRootPath);
                services.AddDbContext<SqliteVittaDbContext>(o => o.UseSqlite(sqlite));
                services.AddScoped<VittaDbContext>(sp => sp.GetRequiredService<SqliteVittaDbContext>());
                break;

            case DatabaseProvider.Postgres:
                services.AddDbContext<PostgresVittaDbContext>(o => o.UseNpgsql(connectionString, ConfigureNpgsql));
                services.AddScoped<VittaDbContext>(sp => sp.GetRequiredService<PostgresVittaDbContext>());
                break;

            default:
                throw new InvalidOperationException($"Provedor de banco nao suportado: {options.Provider}");
        }

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<VittaDbContext>());
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantRepository, TenantRepository>();

        // Escrita
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IPolicyRepository, PolicyRepository>();
        services.AddScoped<IProspectRepository, ProspectRepository>();
        services.AddScoped<IProspectImportRepository, ProspectImportRepository>();
        services.AddScoped<IInsurerRepository, InsurerRepository>();
        services.AddScoped<IPortfolioImportRepository, PortfolioImportRepository>();
        services.AddScoped<IPortfolioOccurrenceRepository, PortfolioOccurrenceRepository>();
        services.AddScoped<Vitta.Application.Features.Portfolio.Analytics.IPortfolioAnalysisRepository, PortfolioAnalysisRepository>();
        services.AddScoped<Vitta.Application.Features.Portfolio.Analytics.IPortfolioAnalyticsSource, PortfolioAnalyticsSource>();
        services.AddScoped<Vitta.Application.Features.Portfolio.Analytics.IPortfolioChangeClock, PortfolioChangeClock>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<Vitta.Application.Features.Auth.IPasskeyRepository, PasskeyRepository>();
        services.AddScoped<IImportTemplateRepository, ImportTemplateRepository>();
        services.AddScoped<IAiSettingsRepository, AiSettingsRepository>();
        services.AddScoped<INotificationSettingsRepository, NotificationSettingsRepository>();
        services.AddScoped<ILeadCaptureSettingsRepository, LeadCaptureSettingsRepository>();
        services.AddScoped<IReferralGroupRepository, ReferralGroupRepository>();
        services.AddScoped<IBrokerSiteRepository, BrokerSiteRepository>();
        services.AddScoped<IContactLogRepository, ContactLogRepository>();
        services.AddScoped<Application.Features.Social.IClientMessageRepository, ClientMessageRepository>();
        services.AddScoped<Application.Features.Notifications.IClientMailRepository, ClientMailRepository>();
        services.AddScoped<Application.Features.Social.ICalendarFeedRepository, CalendarFeedRepository>();
        services.AddScoped<Vitta.Application.Features.Contacts.IContactQueries, ContactQueries>();
        services.AddScoped<ISiteImageRepository, SiteImageRepository>();
        services.AddScoped<ISocialSettingsRepository, SocialSettingsRepository>();
        services.AddScoped<ISocialAccountRepository, SocialAccountRepository>();
        services.AddScoped<ISocialPostRepository, SocialPostRepository>();
        services.AddScoped<Application.Features.Social.ISocialDeliveryRepository, SocialDeliveryRepository>();

        // Area da Vitta
        services.AddScoped<Vitta.Application.Abstractions.Platform.IPlatformSettingsRepository, PlatformSettingsRepository>();
        services.AddScoped<Vitta.Application.Abstractions.Platform.IAuditRepository, AuditRepository>();
        services.AddScoped<Vitta.Application.Abstractions.Platform.IAnnouncementRepository, AnnouncementRepository>();
        services.AddScoped<Vitta.Application.Abstractions.Platform.ILibraryTemplateRepository, LibraryTemplateRepository>();
        services.AddScoped<Vitta.Application.Abstractions.Platform.IUsageRecorder, UsageRecorder>();
        services.AddScoped<Vitta.Application.Abstractions.Platform.IPlanUsageRepository, PlanUsageRepository>();
        services.AddScoped<Vitta.Application.Features.Platform.IProposalRepository, ProposalRepository>();
        services.AddScoped<Application.Features.Platform.IBillingRepository, Repositories.BillingRepository>();
        services.AddScoped<Application.Features.Platform.ILegalAcceptanceRepository, Repositories.LegalAcceptanceRepository>();
        services.AddScoped<Application.Features.Platform.IAccountExporter, Repositories.AccountExporter>();
        services.AddScoped<PlatformQueries>();
        services.AddScoped<Vitta.Application.Abstractions.Platform.IPlatformQueries>(sp => sp.GetRequiredService<PlatformQueries>());
        services.AddScoped<Vitta.Application.Features.Platform.IPlatformAiQueries>(sp => sp.GetRequiredService<PlatformQueries>());
        services.AddScoped<Vitta.Application.Features.Platform.IPlatformSocialQueries>(sp => sp.GetRequiredService<PlatformQueries>());

        // Leitura
        services.AddScoped<IClientQueries, ClientQueries>();
        services.AddScoped<IPolicyQueries, PolicyQueries>();
        services.AddScoped<IProspectQueries, ProspectQueries>();
        services.AddScoped<Vitta.Application.Features.Referrals.IReferralQueries, ReferralQueries>();
        services.AddScoped<PortfolioQueries>();
        services.AddScoped<IPortfolioQueries>(sp => sp.GetRequiredService<PortfolioQueries>());
        services.AddScoped<IDashboardQueries, DashboardQueries>();
        services.AddScoped<Vitta.Application.Features.Portfolio.IOccurrenceQueries, OccurrenceQueries>();
        services.AddScoped<IImportTemplateQueries, ImportTemplateQueries>();
        return services;
    }

    internal static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) =>
        npgsql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, PostgresVittaDbContext.Schema);

    private static string ResolveSqlitePath(string connectionString, string contentRootPath)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (!string.IsNullOrEmpty(builder.DataSource) && builder.DataSource != ":memory:" && !Path.IsPathRooted(builder.DataSource))
        {
            builder.DataSource = Path.Combine(contentRootPath, builder.DataSource);
        }

        return builder.ToString();
    }
}
