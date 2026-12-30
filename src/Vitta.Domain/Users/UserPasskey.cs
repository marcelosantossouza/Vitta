using Vitta.Domain.Common;

namespace Vitta.Domain.Users;

/// <summary>
/// Aparelho em que o usuario entra com rosto ou digital (passkey/WebAuthn, #39). O rosto e a digital nunca saem do
/// aparelho: aqui fica so a chave publica.
/// </summary>
public sealed class UserPasskey : Entity
{
    public const int MaxPerUser = 10;

    private UserPasskey() { } // EF

    public Guid UserId { get; private set; }
    /// <summary>Id da credencial em base64url (dado pelo aparelho, unico).</summary>
    public string CredentialId { get; private set; } = null!;
    public byte[] PublicKey { get; private set; } = [];
    public long SignCount { get; private set; }
    /// <summary>Ex.: "iPhone".</summary>
    public string DeviceName { get; private set; } = null!;
    public DateTimeOffset? LastUsedAt { get; private set; }

    public static UserPasskey Create(Guid userId, string credentialId, byte[] publicKey, long signCount, string? deviceName)
    {
        var name = string.IsNullOrWhiteSpace(deviceName) ? "Aparelho" : deviceName.Trim();
        return new()
        {
            UserId = userId, CredentialId = credentialId, PublicKey = publicKey, SignCount = signCount,
            DeviceName = name.Length > 60 ? name[..60] : name,
        };
    }

    public void RegisterUse(long signCount, DateTimeOffset now)
    {
        (SignCount, LastUsedAt) = (signCount, now);
        Touch();
    }
}
