using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Imports;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Social;
using Vitta.Infrastructure.Ai;
using Vitta.Infrastructure.Auth;
using Vitta.Infrastructure.Imports;
using Vitta.Infrastructure.Notifications;
using Vitta.Infrastructure.Social;

namespace Vitta.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiServiceOptions>(configuration.GetSection(AiServiceOptions.SectionName));
        services.AddHttpClient<IAiService, HttpAiService>((sp, http) =>
        {
            var options = sp.GetRequiredService<IOptions<AiServiceOptions>>().Value;
            http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.Key.Length >= 32, "Auth:Jwt:Key precisa ter ao menos 32 caracteres.")
            .ValidateOnStart();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISpreadsheetReader, SpreadsheetReader>();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<PlatformRuntime>();
        services.AddSingleton<Vitta.Application.Abstractions.Platform.IBackupStatusReader, Platform.BackupStatusReader>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        // Postador de redes sociais: cifra dos tokens (chave no .env) e arte com a marca.
        var social = configuration.GetSection(SocialOptions.SectionName).Get<SocialOptions>() ?? new SocialOptions();
        services.AddSingleton(social);
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.AddSingleton<IPostArtRenderer, PostArtRenderer>();
        services.AddSingleton<Application.Features.Platform.IProposalPdfRenderer, Platform.ProposalPdfRenderer>();
        services.AddHttpClient<IStockPhotoService, PexelsPhotoService>(http => http.Timeout = TimeSpan.FromSeconds(30));
        // Os dois modos ficam registrados: a area da Vitta liga/desliga o simulado na hora (SocialOptions.EffectiveDryRun).
        services.AddSingleton<DryRunMetaClient>();
        services.AddSingleton<DryRunGoogleClient>();
        services.AddHttpClient<MetaGraphClient>(http => http.Timeout = TimeSpan.FromSeconds(60));
        services.AddHttpClient<GoogleBusinessClient>(http => http.Timeout = TimeSpan.FromSeconds(60));
        services.AddTransient<IMetaClient>(sp => social.EffectiveDryRun ? sp.GetRequiredService<DryRunMetaClient>() : sp.GetRequiredService<MetaGraphClient>());
        services.AddTransient<IGoogleBusinessClient>(sp =>
            social.EffectiveDryRun ? sp.GetRequiredService<DryRunGoogleClient>() : sp.GetRequiredService<GoogleBusinessClient>());
        return services;
    }
}
