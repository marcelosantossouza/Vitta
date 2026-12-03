using Vitta.Domain.Common;

namespace Vitta.Domain.Social;

/// <summary>
/// Canal conectado (Pagina do Facebook, perfil do Instagram ou ficha do Google). Um por canal por corretora.
/// Os tokens ficam CIFRADOS (a chave vive no ambiente, fora do banco) e nunca saem da API.
/// </summary>
public sealed class SocialAccount : AggregateRoot, ITenantOwned
{
    public Guid TenantId { get; private set; }

    private SocialAccount() { } // EF

    public SocialChannel Channel { get; private set; }
    /// <summary>Id do canal na rede: Page id, IG user id ou "locations/123".</summary>
    public string ExternalId { get; private set; } = null!;
    /// <summary>Facebook/Instagram: id da Pagina. Google: "accounts/456".</summary>
    public string? ParentExternalId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public string AccessTokenEnc { get; private set; } = null!;
    public string? RefreshTokenEnc { get; private set; }
    /// <summary>Nulo = nao expira (token de Pagina da Meta).</summary>
    public DateTimeOffset? TokenExpiresAt { get; private set; }
    public SocialAccountStatus Status { get; private set; }
    public string? LastError { get; private set; }
    public Guid? ConnectedByUserId { get; private set; }

    public static SocialAccount Connect(SocialChannel channel, string externalId, string? parentExternalId, string displayName,
        string accessTokenEnc, string? refreshTokenEnc, DateTimeOffset? expiresAt, Guid? userId)
    {
        var account = new SocialAccount { Channel = channel };
        account.Reconnect(externalId, parentExternalId, displayName, accessTokenEnc, refreshTokenEnc, expiresAt, userId);
        return account;
    }

    public void Reconnect(string externalId, string? parentExternalId, string displayName,
        string accessTokenEnc, string? refreshTokenEnc, DateTimeOffset? expiresAt, Guid? userId)
    {
        ExternalId = externalId.Trim();
        ParentExternalId = parentExternalId?.Trim();
        DisplayName = SocialText.Clean(displayName, 150) ?? Channel.Label();
        AccessTokenEnc = accessTokenEnc;
        RefreshTokenEnc = refreshTokenEnc ?? RefreshTokenEnc;
        TokenExpiresAt = expiresAt?.ToUniversalTime();
        Status = SocialAccountStatus.Active;
        LastError = null;
        ConnectedByUserId = userId;
        Touch();
    }

    /// <summary>Access token renovado com o refresh token (Google: vale ~1 h).</summary>
    public void UpdateAccessToken(string accessTokenEnc, DateTimeOffset? expiresAt)
    {
        AccessTokenEnc = accessTokenEnc;
        TokenExpiresAt = expiresAt?.ToUniversalTime();
        Touch();
    }

    public void MarkNeedsReconnect(string error)
    {
        Status = SocialAccountStatus.NeedsReconnect;
        LastError = SocialText.Clean(error, 500, multiline: true);
        Touch();
    }

    public bool IsActive => Status == SocialAccountStatus.Active;
}

/// <summary>
/// Conexao em andamento quando a conta tem varias Paginas/fichas: guarda (cifrado) o que a rede devolveu ate o
/// corretor escolher. Vale 30 minutos.
/// </summary>
public sealed class SocialConnectRequest : Entity, ITenantOwned
{
    public Guid TenantId { get; private set; }

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private SocialConnectRequest() { } // EF

    public SocialNetwork Network { get; private set; }
    public string PayloadEnc { get; private set; } = null!;
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid? UserId { get; private set; }

    public static SocialConnectRequest Create(SocialNetwork network, string payloadEnc, Guid? userId, DateTimeOffset now) =>
        new() { Network = network, PayloadEnc = payloadEnc, UserId = userId, ExpiresAt = (now + Lifetime).ToUniversalTime() };

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}
