using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Vitta.Application.Abstractions.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// AES-256-GCM com a chave Social__TokenKey (base64, 32 bytes). Formato: "v1." + base64url(nonce | cifrado | tag).
/// O prefixo de versao permite trocar a chave no futuro sem perder o que ja foi gravado.
/// Duas subchaves derivadas (HKDF): uma cifra, outra assina URLs — a mesma chave nunca serve aos dois usos.
/// </summary>
internal sealed class AesGcmSecretProtector : ISecretProtector
{
    private const string Version = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[]? _encKey;
    private readonly byte[]? _macKey;

    public AesGcmSecretProtector(IOptions<SocialOptions> options)
    {
        var master = Decode(options.Value.TokenKey);
        if (master is null)
        {
            return;
        }

        _encKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, info: "vitta-social-enc"u8.ToArray());
        _macKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, info: "vitta-social-mac"u8.ToArray());
    }

    public bool IsConfigured => _encKey is not null;

    public string Protect(string plaintext)
    {
        var key = Key();
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[NonceSize + plain.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize, plain.Length), output.AsSpan(NonceSize + plain.Length, TagSize));
        return Version + Base64Url(output);
    }

    public string Unprotect(string protectedText)
    {
        var key = Key();
        if (protectedText is null || !protectedText.StartsWith(Version, StringComparison.Ordinal))
        {
            throw new SecretProtectionException("Formato de segredo desconhecido.");
        }

        byte[] data;
        try
        {
            data = FromBase64Url(protectedText[Version.Length..]);
        }
        catch (FormatException ex)
        {
            throw new SecretProtectionException("Segredo corrompido.", ex);
        }

        if (data.Length < NonceSize + TagSize)
        {
            throw new SecretProtectionException("Segredo corrompido.");
        }

        var cipherLength = data.Length - NonceSize - TagSize;
        var plain = new byte[cipherLength];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize, cipherLength), data.AsSpan(NonceSize + cipherLength), plain);
        }
        catch (CryptographicException ex)
        {
            throw new SecretProtectionException("Segredo alterado ou chave diferente (Social__TokenKey mudou?).", ex);
        }

        return Encoding.UTF8.GetString(plain);
    }

    public string Sign(string data)
    {
        var mac = _macKey ?? throw new SecretProtectionException("Social__TokenKey não configurada.");
        return Base64Url(HMACSHA256.HashData(mac, Encoding.UTF8.GetBytes(data))[..16]);
    }

    public bool Verify(string data, string signature)
    {
        if (_macKey is null || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(data));
        var given = Encoding.ASCII.GetBytes(signature);
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    private byte[] Key() => _encKey ?? throw new SecretProtectionException("Social__TokenKey não configurada.");

    private static byte[]? Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(value.Trim());
            return bytes.Length == 32 ? bytes : throw new InvalidOperationException("Social:TokenKey precisa ter 32 bytes em base64 (gere com: openssl rand -base64 32).");
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Social:TokenKey não é base64 válido (gere com: openssl rand -base64 32).", ex);
        }
    }

    private static string Base64Url(ReadOnlySpan<byte> data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var b = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(b.PadRight(b.Length + (4 - b.Length % 4) % 4, '='));
    }
}
