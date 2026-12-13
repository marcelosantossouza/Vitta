using Mediator;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Platform;

/// <summary>Aplica os ajustes salvos da area da Vitta nos servicos de vida longa (ao iniciar e a cada mudanca).</summary>
public sealed class PlatformRuntimeLoader(IPlatformSettingsRepository repo, PlatformRuntime runtime, SocialOptions social)
{
    public async Task LoadAsync(CancellationToken ct = default) => Apply(await repo.GetAsync(ct), runtime, social);

    public static void Apply(PlatformSettings? s, PlatformRuntime runtime, SocialOptions social)
    {
        runtime.EmailFromName = s?.EmailFromName;
        social.DryRunOverride = s?.SocialSimulated;
    }
}

// ---------- E-mail (SMTP) ----------

/// <param name="Configured">Servidor, usuario, senha e remetente no .env.</param>
/// <param name="FromNameOverride">Nome de exibicao salvo na area da Vitta (nulo = o do .env).</param>
public sealed record PlatformEmailDto(
    bool Configured, string? Host, int Port, string? Username, string? From, string FromName, string? FromNameOverride, bool Ssl, string? AppUrl,
    long SentThisMonth);

public sealed record GetPlatformEmailQuery : IQuery<PlatformEmailDto>;

public sealed class GetPlatformEmailHandler(IEmailSender email, IPlatformSettingsRepository platform, IPlatformQueries queries, TimeProvider time)
    : IQueryHandler<GetPlatformEmailQuery, PlatformEmailDto>
{
    public async ValueTask<PlatformEmailDto> Handle(GetPlatformEmailQuery q, CancellationToken ct)
    {
        var s = email.Server;
        var today = DateOnly.FromDateTime(Common.AppClock.ToBrazil(time.GetUtcNow()));
        var month = new DateOnly(today.Year, today.Month, 1);
        var sent = (await queries.UsageAsync(month, null, ct)).Where(r => r.Month == month && r.Metric == UsageCounter.Email).Sum(r => r.Count);
        return new PlatformEmailDto(email.IsConfigured, s.Host, s.Port, MaskUser(s.Username), s.From, s.FromName,
            (await platform.GetAsync(ct))?.EmailFromName, s.Ssl, email.AppUrl, sent);
    }

    /// <summary>"vitta.corretoras@gmail.com" continua visivel (nao e segredo); so a senha nunca sai do servidor.</summary>
    private static string? MaskUser(string? user) => user;
}

public sealed record UpdatePlatformEmailCommand(string? FromName) : ICommand<Result>;

public sealed class UpdatePlatformEmailHandler(IPlatformSettingsRepository platform, PlatformRuntime runtime, SocialOptions social, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<UpdatePlatformEmailCommand, Result>
{
    public async ValueTask<Result> Handle(UpdatePlatformEmailCommand c, CancellationToken ct)
    {
        var s = await platform.GetAsync(ct);
        if (s is null)
        {
            s = PlatformSettings.CreateDefault();
            platform.Add(s);
        }

        if (s.SetEmailFromName(c.FromName) is { IsFailure: true } r)
        {
            return r;
        }

        audit.Write("email.update", null, $"nome de exibição: {s.EmailFromName ?? "(padrão)"}");
        await uow.SaveChangesAsync(ct);
        PlatformRuntimeLoader.Apply(s, runtime, social);
        return Result.Success();
    }
}

public sealed record SendTestEmailCommand(string To) : ICommand<Result>;

public sealed class SendTestEmailHandler(IEmailSender email, AuditLog audit, IUnitOfWork uow) : ICommandHandler<SendTestEmailCommand, Result>
{
    public async ValueTask<Result> Handle(SendTestEmailCommand c, CancellationToken ct)
    {
        var to = (c.To ?? string.Empty).Trim().ToLowerInvariant();
        if (!Portfolio.Analytics.PortfolioAnalysisDelivery.IsEmail(to))
        {
            return Error.Validation("Email.InvalidTo", "Informe um e-mail válido para o teste.");
        }

        if (!email.IsConfigured)
        {
            return Error.Validation("Email.NotConfigured",
                "O SMTP não está configurado no .env do servidor (Email__Host, Email__Username, Email__Password, Email__From).");
        }

        try
        {
            await email.SendAsync(new EmailMessage([to], "Teste de envio — Vitta",
                "<p>Este é um e-mail de teste da <strong>Vitta</strong>. Se chegou, o envio está funcionando.</p>",
                "Este é um e-mail de teste da Vitta. Se chegou, o envio está funcionando."), ct);
        }
        catch (EmailSendException ex)
        {
            return Error.Validation("Email.SendFailed", $"O servidor de e-mail recusou: {ex.Message}");
        }

        audit.Write("email.test", null, to);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Redes sociais (app Meta e projeto Google da Vitta) ----------

/// <param name="ConfigDryRun">Social__DryRun do .env (vale quando a area da Vitta nao escolheu).</param>
/// <param name="Simulated">Modo simulado valendo agora.</param>
/// <param name="ConnectedAccounts">Contas conectadas por rede, somando todas as corretoras.</param>
public sealed record PlatformSocialDto(
    bool TokenKey, bool PublicUrl, string? PublicBaseUrl, string CallbackMeta, string CallbackGoogle, bool MetaConfigured, bool GoogleConfigured,
    bool PhotosConfigured, bool ConfigDryRun, bool? SimulatedOverride, bool Simulated, string? MetaAppMode, string? Notes,
    IReadOnlyDictionary<string, int> ConnectedAccounts, string? PhotosProvider = null);

public sealed record GetPlatformSocialQuery : IQuery<PlatformSocialDto>;

public sealed class GetPlatformSocialHandler(SocialOptions options, ISecretProtector protector, IPlatformSettingsRepository platform, IPlatformSocialQueries social)
    : IQueryHandler<GetPlatformSocialQuery, PlatformSocialDto>
{
    public async ValueTask<PlatformSocialDto> Handle(GetPlatformSocialQuery q, CancellationToken ct)
    {
        var s = await platform.GetAsync(ct);
        var metaOk = !string.IsNullOrWhiteSpace(options.Meta.AppId) && !string.IsNullOrWhiteSpace(options.Meta.AppSecret);
        var googleOk = !string.IsNullOrWhiteSpace(options.Google.ClientId) && !string.IsNullOrWhiteSpace(options.Google.ClientSecret);
        return new PlatformSocialDto(protector.IsConfigured, !string.IsNullOrWhiteSpace(options.PublicBaseUrl), options.PublicBaseUrl,
            options.CallbackUrl(SocialNetwork.Meta), options.CallbackUrl(SocialNetwork.Google), metaOk, googleOk,
            options.Photos.IsConfigured, options.DryRun, s?.SocialSimulated, options.EffectiveDryRun,
            s?.MetaAppMode, s?.SocialNotes, await social.ConnectedByChannelAsync(ct), options.Photos.Provider);
    }
}

/// <summary>Contas conectadas em todas as corretoras (so contagem).</summary>
public interface IPlatformSocialQueries
{
    Task<IReadOnlyDictionary<string, int>> ConnectedByChannelAsync(CancellationToken ct = default);
}

/// <param name="Simulated">Nulo = volta ao do .env.</param>
public sealed record UpdatePlatformSocialCommand(bool? Simulated, string? MetaAppMode, string? Notes) : ICommand<Result>;

public sealed class UpdatePlatformSocialHandler(IPlatformSettingsRepository platform, PlatformRuntime runtime, SocialOptions social, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<UpdatePlatformSocialCommand, Result>
{
    public async ValueTask<Result> Handle(UpdatePlatformSocialCommand c, CancellationToken ct)
    {
        var s = await platform.GetAsync(ct);
        if (s is null)
        {
            s = PlatformSettings.CreateDefault();
            platform.Add(s);
        }

        if (s.SetSocial(c.Simulated, c.MetaAppMode, c.Notes) is { IsFailure: true } r)
        {
            return r;
        }

        audit.Write("social.update", null, $"simulado: {c.Simulated?.ToString() ?? "padrão do .env"}; meta: {s.MetaAppMode ?? "-"}");
        await uow.SaveChangesAsync(ct);
        PlatformRuntimeLoader.Apply(s, runtime, social);
        return Result.Success();
    }
}
