using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Imports;
using Vitta.Domain.Contacts;
using Vitta.Domain.Insurers;
using Vitta.Domain.Referrals;
using Vitta.Domain.Policies;
using Vitta.Domain.Portfolio;
using Vitta.Domain.Prospects;
using Vitta.Domain.Settings;
using Vitta.Domain.Social;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Persistence.Context;

/// <summary>
/// Contexto base, independente de banco. Repositorios e o resto do sistema dependem SO deste tipo.
/// Cada banco tem uma subclasse (<see cref="SqliteVittaDbContext"/>, <see cref="PostgresVittaDbContext"/>)
/// apenas para que as migrations de cada provedor fiquem separadas (Migrations/Sqlite, Migrations/Postgres).
/// <para>
/// Isolamento entre corretoras: todo dado <see cref="ITenantOwned"/> (e os usuarios) so aparece para a corretora
/// atual (<see cref="ITenantContext"/>), por um filtro global; sem corretora, as consultas voltam vazias. Ao salvar,
/// o TenantId e preenchido com a corretora atual, e alterar/excluir dado de outra corretora lanca excecao.
/// Consultas que precisam cruzar corretoras (login, endereco das paginas publicas) usam IgnoreQueryFilters
/// em metodos explicitos dos repositorios.
/// </para>
/// </summary>
public abstract class VittaDbContext(DbContextOptions options, ITenantContext tenant) : DbContext(options), IUnitOfWork
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Insurer> Insurers => Set<Insurer>();
    public DbSet<ReferralGroup> ReferralGroups => Set<ReferralGroup>();
    public DbSet<BrokerSite> BrokerSites => Set<BrokerSite>();
    public DbSet<ContactLog> ContactLogs => Set<ContactLog>();
    public DbSet<SiteImage> SiteImages => Set<SiteImage>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Prospect> Prospects => Set<Prospect>();
    public DbSet<ProspectImport> ProspectImports => Set<ProspectImport>();
    public DbSet<PortfolioImport> PortfolioImports => Set<PortfolioImport>();
    public DbSet<PortfolioOccurrence> PortfolioOccurrences => Set<PortfolioOccurrence>();
    public DbSet<PortfolioAnalysis> PortfolioAnalyses => Set<PortfolioAnalysis>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPasskey> UserPasskeys => Set<UserPasskey>();
    public DbSet<ImportTemplate> ImportTemplates => Set<ImportTemplate>();
    public DbSet<AiSettings> AiSettings => Set<AiSettings>();
    public DbSet<NotificationSettings> NotificationSettings => Set<NotificationSettings>();
    public DbSet<ClientMailSettings> ClientMailSettings => Set<ClientMailSettings>();
    public DbSet<LeadCaptureSettings> LeadCaptureSettings => Set<LeadCaptureSettings>();
    public DbSet<SocialSettings> SocialSettings => Set<SocialSettings>();
    public DbSet<SocialAccount> SocialAccounts => Set<SocialAccount>();
    public DbSet<SocialConnectRequest> SocialConnectRequests => Set<SocialConnectRequest>();
    public DbSet<SocialPost> SocialPosts => Set<SocialPost>();
    public DbSet<SocialPostImage> SocialPostImages => Set<SocialPostImage>();
    public DbSet<SocialPostPhoto> SocialPostPhotos => Set<SocialPostPhoto>();
    public DbSet<SocialPostDelivery> SocialPostDeliveries => Set<SocialPostDelivery>();
    public DbSet<Domain.Platform.PlatformSettings> PlatformSettings => Set<Domain.Platform.PlatformSettings>();
    public DbSet<Domain.Platform.AuditEntry> AuditEntries => Set<Domain.Platform.AuditEntry>();
    public DbSet<Domain.Platform.Announcement> Announcements => Set<Domain.Platform.Announcement>();
    public DbSet<Domain.Platform.UsageCounter> UsageCounters => Set<Domain.Platform.UsageCounter>();
    public DbSet<Domain.Platform.LibraryTemplate> LibraryTemplates => Set<Domain.Platform.LibraryTemplate>();
    public DbSet<Domain.Platform.PlanUsage> PlanUsages => Set<Domain.Platform.PlanUsage>();
    public DbSet<Domain.Platform.Proposal> Proposals => Set<Domain.Platform.Proposal>();
    public DbSet<Domain.Platform.Subscription> Subscriptions => Set<Domain.Platform.Subscription>();
    public DbSet<Domain.Platform.Invoice> Invoices => Set<Domain.Platform.Invoice>();
    public DbSet<Domain.Platform.LegalAcceptance> LegalAcceptances => Set<Domain.Platform.LegalAcceptance>();
    public DbSet<Domain.Clients.ClientMessage> ClientMessages => Set<Domain.Clients.ClientMessage>();

    /// <summary>Lido pelo filtro global a cada consulta (o EF parametriza a propriedade do contexto).</summary>
    public Guid? CurrentTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(VittaDbContext).Assembly);

        foreach (var type in modelBuilder.Model.GetEntityTypes().Where(t => !t.IsOwned() && typeof(ITenantOwned).IsAssignableFrom(t.ClrType)).ToList())
        {
            var entity = modelBuilder.Entity(type.ClrType);
            entity.HasOne(typeof(Tenant)).WithMany().HasForeignKey(nameof(ITenantOwned.TenantId)).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(TenantFilter(type.ClrType));
        }

        modelBuilder.Entity<User>().HasQueryFilter(u => u.TenantId == CurrentTenantId);
    }

    /// <summary>e => e.TenantId == this.CurrentTenantId (sem corretora atual, nada confere).</summary>
    private LambdaExpression TenantFilter(Type clrType)
    {
        var e = Expression.Parameter(clrType, "e");
        var tenantId = Expression.Convert(Expression.Property(e, nameof(ITenantOwned.TenantId)), typeof(Guid?));
        var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
        return Expression.Lambda(Expression.Equal(tenantId, current), e);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampTenant()
    {
        var current = CurrentTenantId;
        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.Entity)
            {
                case ITenantOwned owned:
                    if (entry.State == EntityState.Added && owned.TenantId == Guid.Empty)
                    {
                        entry.Property(nameof(ITenantOwned.TenantId)).CurrentValue =
                            current ?? throw new TenantIsolationException($"{entry.Metadata.ClrType.Name} salvo sem corretora definida.");
                    }
                    else if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                             && current is { } t && owned.TenantId != t)
                    {
                        throw new TenantIsolationException($"{entry.Metadata.ClrType.Name} de outra corretora não pode ser alterado.");
                    }
                    else if (entry.State is EntityState.Modified or EntityState.Deleted && current is null)
                    {
                        throw new TenantIsolationException($"{entry.Metadata.ClrType.Name} alterado sem corretora definida.");
                    }

                    break;

                // Usuario: o e-mail e unico em toda a Vitta e o login acontece antes de saber a corretora, por isso
                // alteracoes de usuario nao sao barradas aqui (os repositorios ja so devolvem usuarios da corretora).
                case User { TenantId: null, IsSuperAdmin: false } when entry.State == EntityState.Added:
                    entry.Property(nameof(User.TenantId)).CurrentValue =
                        current ?? throw new TenantIsolationException("Usuário salvo sem corretora definida.");
                    break;
            }
        }
    }

    // Futuro: despachar DomainEvents dos AggregateRoots apos o SaveChanges (outbox ou in-process).
}

/// <summary>Tentativa de gravar dado fora da corretora atual: erro de programacao, nunca do usuario.</summary>
public sealed class TenantIsolationException(string message) : InvalidOperationException(message);
