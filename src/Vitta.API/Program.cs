using System.Text.Json.Serialization;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Vitta.API.Endpoints;
using Vitta.API.Infrastructure;
using Vitta.Application;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Behaviors;
using Vitta.Application.Features.Auth;
using Vitta.Infrastructure;
using Vitta.Infrastructure.Auth;
using Vitta.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddPersistence(builder.Configuration, builder.Environment.ContentRootPath);

// Mediator (martinothamar/Mediator, MIT) - dispatcher gerado em tempo de compilacao.
builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.Assemblies = [typeof(Vitta.Application.AssemblyReference)];
    options.PipelineBehaviors = [typeof(LoggingBehavior<,>), typeof(ValidationBehavior<,>)];
});

// Enums trafegam como texto ("Active", "Won"...), mais legivel para o front e para quem le a API.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ---- Autenticacao (JWT) ----
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpCurrentUser>());
builder.Services.AddScoped<Vitta.Application.Abstractions.Platform.IActorContext>(sp => sp.GetRequiredService<HttpCurrentUser>());
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Issuer,
            ValidAudience = jwt.Value.Audience,
            IssuerSigningKey = jwt.Value.SigningKey(),
            NameClaimType = "name",
            RoleClaimType = AuthPolicies.RoleClaim,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        bearer.Events = new JwtBearerEvents { OnTokenValidated = AuthPolicies.OnTokenValidated };
    });
builder.Services.AddVittaAuthorization();

// Pagina publica de captacao: no maximo 5 envios por minuto por IP (contra spam).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(PublicEndpoints.RateLimitPolicy, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
    // Sem login: folga para um escritorio inteiro atras do mesmo IP.
    o.AddPolicy(AuthEndpoints.PasskeyRateLimit, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 40, Window = TimeSpan.FromMinutes(1) }));
});

// Atras do Caddy (rede interna do Docker): o IP real do visitante vem no X-Forwarded-For.
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear(); // a API so e alcancavel pelo proxy (porta nao exposta), entao confia no cabecalho dele
    o.KnownProxies.Clear();
});
builder.Services.Configure<SeedAdminOptions>(builder.Configuration.GetSection(SeedAdminOptions.SectionName));
builder.Services.Configure<SuperAdminOptions>(builder.Configuration.GetSection(SuperAdminOptions.SectionName));
// Enderecos das corretoras ({slug}.BaseDomain) e corretora padrao do dominio principal.
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection(TenancyOptions.SectionName).Get<TenancyOptions>() ?? new TenancyOptions());
builder.Services.AddScoped<AdminUserSeeder>();
builder.Services.AddHostedService<Vitta.API.Infrastructure.DailyDigestScheduler>();
builder.Services.AddHostedService<Vitta.API.Infrastructure.SocialPublishScheduler>();
builder.Services.AddHostedService<Vitta.API.Infrastructure.ClientMailScheduler>();
builder.Services.AddHostedService<Vitta.API.Infrastructure.PortfolioAnalysisScheduler>();
builder.Services.AddHostedService<Vitta.API.Infrastructure.PlanUsageScheduler>();
builder.Services.AddHostedService<Vitta.API.Infrastructure.BillingScheduler>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<BearerSecuritySchemeTransformer>());
builder.Services.AddHealthChecks();

const string ClientCorsPolicy = "client";
builder.Services.AddCors(o => o.AddPolicy(ClientCorsPolicy, p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:4300"])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(o => o.WithTitle("Vitta API")); // /scalar
}

app.UseForwardedHeaders();
app.UseCors(ClientCorsPolicy);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

await app.Services.MigrateIfConfiguredAsync();
await using (var scope = app.Services.CreateAsyncScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<AdminUserSeeder>();
    await seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<IOptions<SeedAdminOptions>>().Value,
        scope.ServiceProvider.GetRequiredService<TenancyOptions>());
    await seeder.SeedSuperAdminAsync(scope.ServiceProvider.GetRequiredService<IOptions<SuperAdminOptions>>().Value);
    // Ajustes da area da Vitta (nome do remetente, modo simulado das redes) valem desde o inicio.
    await scope.ServiceProvider.GetRequiredService<Vitta.Application.Features.Platform.PlatformRuntimeLoader>().LoadAsync();
}

app.MapHealthChecks("/health");

var api = app.MapGroup("/api");
api.MapAuthEndpoints(); // login e publico; o restante exige token
api.MapPublicEndpoints(); // pagina de captacao (sem login, com limite por IP)
api.MapPublicSocialEndpoints(); // arte dos posts para a Meta/Google (URL assinada)

api.MapGroup("").RequireAuthorization().MapInsurerEndpoints(); // catalogo global: corretoras leem, superadmin cadastra
api.MapPlatformEndpoints(); // area da Vitta (superadmin)
api.MapPlatformSharedEndpoints(); // saida do suporte, avisos e logos

// Dia a dia: so usuarios de corretora (o banco ja filtra pela corretora do token).
var secured = api.MapGroup("").RequireAuthorization(AuthPolicies.TenantMember)
    .AddEndpointFilter<Vitta.API.Infrastructure.ReadOnlyBillingFilter>(); // inadimplente alem do limite: so leitura (#19)
secured.MapDashboardEndpoints();
secured.MapClientEndpoints();
secured.MapPolicyEndpoints();
secured.MapProspectEndpoints();
secured.MapPortfolioEndpoints();
secured.MapOccurrenceEndpoints();
secured.MapPortfolioAnalysisEndpoints();
secured.MapImportTemplateEndpoints();
secured.MapSettingsEndpoints();
secured.MapUserEndpoints();
secured.MapReferralEndpoints();
secured.MapContactEndpoints();
secured.MapSocialEndpoints();

app.Run();

public partial class Program; // para testes de integracao (WebApplicationFactory)
