using System.Text.Json;
using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Tenancy;
using Vitta.Domain.Common;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

public sealed record SocialAccountDto(
    SocialChannel Channel, string DisplayName, SocialAccountStatus Status, string? LastError, DateTimeOffset ConnectedAt, DateTimeOffset? TokenExpiresAt);

/// <param name="Server">O que a equipe da Vitta ja configurou no servidor (.env).</param>
/// <param name="Checklist">O que falta a corretora preencher para aprovar posts.</param>
public sealed record SocialAccountsDto(SocialServerStatus Server, IReadOnlyList<SocialAccountDto> Accounts, SocialChecklist Checklist);

public sealed record SocialServerStatus(bool TokenKey, bool PublicUrl, bool Meta, bool Google, bool DryRun);

public sealed record SocialChecklist(bool Susep, bool Logo, bool BrokerName, bool Preferences);

public static class SocialConnectErrors
{
    public static readonly Error NotConfigured = Error.Validation("Social.NotConfigured",
        "A conexão com esta rede ainda não foi configurada no servidor da Vitta. Fale com a equipe da Vitta.");
    public static readonly Error InvalidState = Error.Validation("Social.InvalidState", "O login expirou ou não veio desta tela. Clique em Conectar de novo.");
    public static readonly Error InvalidReturnUrl = Error.Validation("Social.InvalidReturnUrl", "Endereço de retorno inválido.");
    public static readonly Error RequestNotFound = Error.NotFound("Social.RequestNotFound", "A escolha expirou. Clique em Conectar de novo.");
    public static readonly Error OptionNotFound = Error.Validation("Social.OptionNotFound", "Opção inválida.");
    public static readonly Error NoPages = Error.Validation("Social.NoPages",
        "Nenhuma Página do Facebook encontrada nesta conta. Crie uma Página (ou peça para ser administrador dela) e conecte de novo.");
    public static readonly Error NoLocations = Error.Validation("Social.NoLocations",
        "Nenhuma ficha do Google Meu Negócio encontrada nesta conta. Confira se você é proprietário ou administrador da ficha.");
}

// ---------- Listar ----------

public sealed record GetSocialAccountsQuery : IQuery<SocialAccountsDto>;

public sealed class GetSocialAccountsHandler(
    ISocialAccountRepository accounts, ISocialSettingsRepository settings, SocialBrandService brands, SocialOptions options, ISecretProtector protector)
    : IQueryHandler<GetSocialAccountsQuery, SocialAccountsDto>
{
    public async ValueTask<SocialAccountsDto> Handle(GetSocialAccountsQuery q, CancellationToken ct)
    {
        var list = (await accounts.ListAsync(ct))
            .Select(a => new SocialAccountDto(a.Channel, a.DisplayName, a.Status, a.LastError, a.UpdatedAt ?? a.CreatedAt, a.TokenExpiresAt)).ToList();
        var brand = await brands.GetAsync(ct);
        var server = new SocialServerStatus(protector.IsConfigured, !string.IsNullOrWhiteSpace(options.PublicBaseUrl),
            options.IsConfigured(SocialNetwork.Meta), options.IsConfigured(SocialNetwork.Google), options.EffectiveDryRun);
        var checklist = new SocialChecklist(!string.IsNullOrWhiteSpace(brand.Brand.Susep), brand.Logo is not null,
            brand.Brand.Name != "Corretora", await settings.GetAsync(ct) is not null);
        return new SocialAccountsDto(server, list, checklist);
    }
}

// ---------- Conectar (inicio) ----------

/// <param name="ReturnUrl">Tela para onde voltar depois do login (endereco da propria corretora).</param>
public sealed record StartSocialConnectCommand(SocialNetwork Network, string ReturnUrl) : ICommand<Result<string>>;

/// <summary>Conteudo do "state" do OAuth (cifrado): quem pediu, de qual corretora, para onde voltar e ate quando vale.</summary>
internal sealed record SocialOAuthState(Guid TenantId, Guid? UserId, SocialNetwork Network, string ReturnUrl, DateTimeOffset ExpiresAt, string Nonce);

public sealed class StartSocialConnectHandler(
    SocialOptions options, ISecretProtector protector, IMetaClient meta, IGoogleBusinessClient google, ITenantContext tenant,
    ICurrentUser user, TenantResolver resolver, TimeProvider time) : ICommandHandler<StartSocialConnectCommand, Result<string>>
{
    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(15);

    public async ValueTask<Result<string>> Handle(StartSocialConnectCommand c, CancellationToken ct)
    {
        if (!protector.IsConfigured || string.IsNullOrWhiteSpace(options.PublicBaseUrl) || !options.IsConfigured(c.Network))
        {
            return SocialConnectErrors.NotConfigured;
        }

        var tenantId = tenant.TenantId!.Value;
        if (!await IsOwnReturnUrlAsync(c.ReturnUrl, tenantId, ct))
        {
            return SocialConnectErrors.InvalidReturnUrl;
        }

        var state = protector.Protect(JsonSerializer.Serialize(new SocialOAuthState(
            tenantId, user.UserId, c.Network, c.ReturnUrl, time.GetUtcNow() + StateLifetime, Guid.NewGuid().ToString("N"))));
        var redirect = options.CallbackUrl(c.Network);
        return c.Network == SocialNetwork.Meta ? meta.AuthorizeUrl(state, redirect) : google.AuthorizeUrl(state, redirect);
    }

    /// <summary>So volta para enderecos da propria corretora (ou o dominio principal / localhost em desenvolvimento).</summary>
    private async Task<bool> IsOwnReturnUrlAsync(string? url, Guid tenantId, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return false;
        }

        if (uri.Scheme == "http" && !uri.IsLoopback)
        {
            return false;
        }

        if (uri.IsLoopback || (Uri.TryCreate(options.PublicBaseUrl, UriKind.Absolute, out var main) && main.Host.Equals(uri.Host, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return await resolver.ResolveAsync(uri.Host, null, ct) is { MatchedByHost: true } match && match.TenantId == tenantId;
    }
}

// ---------- Conectar (volta do login) ----------

/// <summary>Resultado do callback: sempre redireciona de volta para a tela, com o desfecho na URL.</summary>
public sealed record SocialConnectOutcome(string RedirectUrl);

public sealed record CompleteSocialConnectCommand(SocialNetwork Network, string? Code, string? State, string? Error) : ICommand<SocialConnectOutcome>;

public sealed class CompleteSocialConnectHandler(
    ISecretProtector protector, ITenantContext tenant, SocialConnector connector, TimeProvider time, SocialOptions options,
    ILogger<CompleteSocialConnectHandler> logger) : ICommandHandler<CompleteSocialConnectCommand, SocialConnectOutcome>
{
    public async ValueTask<SocialConnectOutcome> Handle(CompleteSocialConnectCommand c, CancellationToken ct)
    {
        SocialOAuthState? state = null;
        try
        {
            state = JsonSerializer.Deserialize<SocialOAuthState>(protector.Unprotect(c.State ?? string.Empty));
        }
        catch (Exception ex) when (ex is SecretProtectionException or JsonException)
        {
            logger.LogWarning("Callback de OAuth com state invalido ({Network}).", c.Network);
        }

        if (state is null || state.Network != c.Network || state.ExpiresAt < time.GetUtcNow())
        {
            // Sem state valido nao sabemos de qual corretora e: volta para o dominio principal.
            return new SocialConnectOutcome(WithResult((options.PublicBaseUrl ?? "/").TrimEnd('/') + "/configuracoes", "erro", SocialConnectErrors.InvalidState.Message));
        }

        if (!string.IsNullOrEmpty(c.Error) || string.IsNullOrEmpty(c.Code))
        {
            var message = c.Error == "access_denied" ? "Conexão cancelada." : "A rede não autorizou a conexão. Tente de novo.";
            return new SocialConnectOutcome(WithResult(state.ReturnUrl, "erro", message));
        }

        tenant.Use(state.TenantId);
        var result = await connector.ConnectAsync(c.Network, c.Code, state.UserId, ct);
        if (result.IsFailure)
        {
            return new SocialConnectOutcome(WithResult(state.ReturnUrl, "erro", result.Error.Message));
        }

        return new SocialConnectOutcome(result.Value is { } requestId
            ? WithResult(state.ReturnUrl, "escolher", null, requestId)
            : WithResult(state.ReturnUrl, "conectado", null));
    }

    internal static string WithResult(string url, string outcome, string? message, Guid? requestId = null)
    {
        var query = $"redes={outcome}"
            + (message is null ? string.Empty : "&msg=" + Uri.EscapeDataString(message))
            + (requestId is null ? string.Empty : $"&pedido={requestId}");
        return url + (url.Contains('?') ? "&" : "?") + query;
    }
}

// ---------- Escolher Pagina / ficha ----------

public sealed record SocialConnectOptionDto(string Id, string Label, string? Detail);

public sealed record SocialConnectRequestDto(Guid Id, SocialNetwork Network, IReadOnlyList<SocialConnectOptionDto> Options);

public sealed record GetSocialConnectRequestQuery(Guid Id) : IQuery<Result<SocialConnectRequestDto>>;

public sealed class GetSocialConnectRequestHandler(SocialConnector connector) : IQueryHandler<GetSocialConnectRequestQuery, Result<SocialConnectRequestDto>>
{
    public async ValueTask<Result<SocialConnectRequestDto>> Handle(GetSocialConnectRequestQuery q, CancellationToken ct) =>
        await connector.GetRequestAsync(q.Id, ct);
}

public sealed record ChooseSocialConnectCommand(Guid Id, string OptionId) : ICommand<Result>;

public sealed class ChooseSocialConnectHandler(SocialConnector connector) : ICommandHandler<ChooseSocialConnectCommand, Result>
{
    public async ValueTask<Result> Handle(ChooseSocialConnectCommand c, CancellationToken ct) => await connector.ChooseAsync(c.Id, c.OptionId, ct);
}

// ---------- Desconectar ----------

public sealed record DisconnectSocialCommand(SocialNetwork Network) : ICommand<Result>;

public sealed class DisconnectSocialHandler(ISocialAccountRepository accounts, IUnitOfWork uow) : ICommandHandler<DisconnectSocialCommand, Result>
{
    public async ValueTask<Result> Handle(DisconnectSocialCommand c, CancellationToken ct)
    {
        // Apaga os tokens junto com a conta. Posts ja aprovados para esta rede falham com "conta desconectada".
        foreach (var account in (await accounts.ListAsync(ct)).Where(a => a.Channel.NetworkOf() == c.Network))
        {
            accounts.Remove(account);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
