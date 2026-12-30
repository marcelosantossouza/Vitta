using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Vitta.Application.Features.Auth;
using Vitta.Domain.Users;

namespace Vitta.Infrastructure.Auth;

/// <summary>
/// WebAuthn com a Fido2NetLib. O aparelho vale para o dominio principal (Email:AppUrl) e os subdominios dele; se o dominio
/// mudar, cada pessoa ativa de novo. O desafio fica na memoria, vale 5 minutos e so pode ser usado uma vez.
/// </summary>
internal sealed class PasskeyService(IConfiguration configuration, ILogger<PasskeyService> logger) : IPasskeyService, IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly MemoryCache _pending = new(new MemoryCacheOptions { SizeLimit = 20_000 });
    private readonly Uri? _app = Uri.TryCreate(
        configuration["Email:AppUrl"] is { Length: > 0 } url ? url : configuration["Social:PublicBaseUrl"], UriKind.Absolute, out var u) ? u : null;

    private sealed record Pending(string Options, Guid? UserId);

    public bool Supports(string? origin) =>
        _app is not null && Uri.TryCreate(origin, UriKind.Absolute, out var o) && o.Scheme == _app.Scheme && o.Port == _app.Port
        && (o.Host == _app.Host || o.Host.EndsWith("." + _app.Host, StringComparison.OrdinalIgnoreCase));

    private Fido2 Fido(string origin) => new(new Fido2Configuration
    {
        RPID = _app!.Host,
        RPName = "Vitta",
        Origins = new HashSet<string> { origin },
    });

    public PasskeyChallenge StartRegistration(User user, IEnumerable<string> existingCredentialIds, string origin)
    {
        var options = Fido(origin).RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Id = user.Id.ToByteArray(), Name = user.Email, DisplayName = user.Name },
            ExcludeCredentials = existingCredentialIds.Select(id => new PublicKeyCredentialDescriptor(Base64UrlDecode(id))).ToList(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                AuthenticatorAttachment = AuthenticatorAttachment.Platform,
                ResidentKey = ResidentKeyRequirement.Required,
                UserVerification = UserVerificationRequirement.Required,
            },
            AttestationPreference = AttestationConveyancePreference.None,
            PubKeyCredParams = [PubKeyCredParam.ES256, PubKeyCredParam.RS256],
        });
        return Keep(options.ToJson(), user.Id);
    }

    public async Task<NewPasskey?> FinishRegistrationAsync(string ticket, JsonElement credential, Guid userId, string origin, CancellationToken ct = default)
    {
        if (Take(ticket) is not { UserId: { } owner } pending || owner != userId)
        {
            return null;
        }

        try
        {
            var created = await Fido(origin).MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = credential.Deserialize<AuthenticatorAttestationRawResponse>()!,
                OriginalOptions = CredentialCreateOptions.FromJson(pending.Options),
                IsCredentialIdUniqueToUserCallback = (_, _) => Task.FromResult(true), // conferido no banco (indice unico)
            }, ct);
            return new NewPasskey(Base64UrlEncode(created.Id), created.PublicKey, created.SignCount);
        }
        catch (Exception ex) when (IsBadResponse(ex))
        {
            logger.LogWarning("Aparelho nao ativado para rosto/digital: {Error}", ex.Message);
            return null;
        }
    }

    public PasskeyChallenge StartLogin(string origin) =>
        Keep(Fido(origin).GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [], // o aparelho mostra as contas que tem: nao precisa digitar o e-mail
            UserVerification = UserVerificationRequirement.Required,
        }).ToJson(), null);

    public string? CredentialIdOf(JsonElement credential)
    {
        try
        {
            return credential.ValueKind == JsonValueKind.Object && credential.TryGetProperty("rawId", out var id) && id.GetString() is { Length: > 0 and < 1400 } raw
                ? Base64UrlEncode(Base64UrlDecode(raw))
                : null;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task<long?> FinishLoginAsync(string ticket, JsonElement credential, UserPasskey passkey, string origin, CancellationToken ct = default)
    {
        if (Take(ticket) is not { UserId: null } pending)
        {
            return null;
        }

        try
        {
            var owner = passkey.UserId.ToByteArray();
            var result = await Fido(origin).MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = credential.Deserialize<AuthenticatorAssertionRawResponse>()!,
                OriginalOptions = AssertionOptions.FromJson(pending.Options),
                StoredPublicKey = passkey.PublicKey,
                StoredSignatureCounter = (uint)passkey.SignCount,
                IsUserHandleOwnerOfCredentialIdCallback = (p, _) => Task.FromResult(p.UserHandle.AsSpan().SequenceEqual(owner)),
            }, ct);
            return result.SignCount;
        }
        catch (Exception ex) when (IsBadResponse(ex))
        {
            logger.LogWarning("Entrada com rosto/digital recusada: {Error}", ex.Message);
            return null;
        }
    }

    /// <summary>Resposta malformada ou assinatura que nao confere: vem de fora, entao vira "nao confirmado".</summary>
    private static bool IsBadResponse(Exception ex) =>
        ex is Fido2VerificationException or JsonException or FormatException or ArgumentException or InvalidOperationException
            or NullReferenceException or CryptographicException or System.Formats.Cbor.CborContentException;

    private PasskeyChallenge Keep(string options, Guid? userId)
    {
        var ticket = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        _pending.Set(ticket, new Pending(options, userId), new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime, Size = 1 });
        return new PasskeyChallenge(ticket, JsonSerializer.Deserialize<JsonElement>(options));
    }

    private Pending? Take(string ticket)
    {
        lock (_pending) // uso unico mesmo com duas chamadas juntas
        {
            var pending = _pending.Get<Pending>(ticket);
            _pending.Remove(ticket);
            return pending;
        }
    }

    private static string Base64UrlEncode(byte[] data) => System.Buffers.Text.Base64Url.EncodeToString(data);
    private static byte[] Base64UrlDecode(string text) => System.Buffers.Text.Base64Url.DecodeFromChars(text);

    public void Dispose() => _pending.Dispose();
}
