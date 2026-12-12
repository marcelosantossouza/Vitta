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
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        // Postador de redes sociais: cifra dos tokens (chave no .env) e arte com a marca.
        var social = configuration.GetSection(SocialOptions.SectionName).Get<SocialOptions>() ?? new SocialOptions();
        services.AddSingleton(social);
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.AddSingleton<IPostArtRenderer, PostArtRenderer>();
        services.AddHttpClient<IStockPhotoService, PexelsPhotoService>(http => http.Timeout = TimeSpan.FromSeconds(30));
        if (social.DryRun)
        {
            services.AddSingleton<IMetaClient, DryRunMetaClient>();
            services.AddSingleton<IGoogleBusinessClient, DryRunGoogleClient>();
        }
        else
        {
            services.AddHttpClient<IMetaClient, MetaGraphClient>(http => http.Timeout = TimeSpan.FromSeconds(60));
            services.AddHttpClient<IGoogleBusinessClient, GoogleBusinessClient>(http => http.Timeout = TimeSpan.FromSeconds(60));
        }
        return services;
    }
}
