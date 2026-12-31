using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Vitta.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registra validadores. O Mediator em si e registrado no host (Vitta.API) porque
    /// o source generator precisa rodar no projeto executavel.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("pt-BR");
        services.AddValidatorsFromAssembly(AssemblyReference.Assembly, includeInternalTypes: true);
        services.AddScoped<Features.Tenancy.TenantResolver>();
        services.AddScoped<Features.Social.SocialBrandService>();
        services.AddScoped<Features.Notifications.ClientMailComposer>();
        services.AddScoped<Features.Social.SocialGenerator>();
        services.AddScoped<Features.Social.SocialArtService>();
        services.AddScoped<Features.Social.SocialPhotoService>();
        services.AddScoped<Features.Social.BirthdayPhotos>();
        services.AddScoped<Features.Social.SocialConnector>();
        services.AddScoped<Features.Platform.AuditLog>();
        services.AddScoped<Features.Platform.AiChoiceResolver>();
        services.AddScoped<Features.Platform.ModuleGate>();
        services.AddScoped<Features.Platform.PlanCatalogProvider>();
        services.AddScoped<Features.Platform.BillingSettingsProvider>();
        services.AddScoped<Features.Platform.BillingGate>();
        services.AddScoped<Features.Platform.PlanGate>();
        services.AddScoped<Features.Platform.ImportTemplateSource>();
        services.AddScoped<Features.Platform.PlatformRuntimeLoader>();
        services.AddSingleton<Abstractions.Platform.IJobMonitor, Abstractions.Platform.JobMonitor>();
        return services;
    }
}
