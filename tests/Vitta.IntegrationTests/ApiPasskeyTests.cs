using System.Buffers.Binary;
using System.Buffers.Text;
using System.Formats.Cbor;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Vitta.IntegrationTests;

/// <summary>Entrar com rosto ou digital (#39), com um "aparelho" em memoria que assina de verdade (ES256).</summary>
public sealed class ApiPasskeyTests(ApiSocialTests.Api api) : IClassFixture<ApiSocialTests.Api>
{
    private const string Password = "Senha@forte1", Origin = "https://vitta.test";

    private sealed class Device
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private readonly byte[] _id = RandomNumberGenerator.GetBytes(32);
        private string? _user;
        private static string B64(byte[] data) => Base64Url.EncodeToString(data);

        private static byte[] ClientData(string type, JsonElement options, string origin) => Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { type, challenge = options.GetProperty("challenge").GetString(), origin, crossOrigin = false }));

        private static byte[] AuthData(byte flags, byte[]? extra = null)
        {
            var count = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(count, 0); // passkey sincronizada (iCloud/Google) sempre manda zero
            return [.. SHA256.HashData("vitta.test"u8), flags, .. count, .. extra ?? []];
        }

        public object Create(JsonElement options, string origin = Origin)
        {
            _user = options.GetProperty("user").GetProperty("id").GetString();
            var q = _key.ExportParameters(false).Q;
            var cose = new CborWriter(CborConformanceMode.Ctap2Canonical);
            cose.WriteStartMap(5);
            cose.WriteInt32(1); cose.WriteInt32(2);
            cose.WriteInt32(3); cose.WriteInt32(-7);
            cose.WriteInt32(-1); cose.WriteInt32(1);
            cose.WriteInt32(-2); cose.WriteByteString(q.X!);
            cose.WriteInt32(-3); cose.WriteByteString(q.Y!);
            cose.WriteEndMap();
            var attestation = new CborWriter(CborConformanceMode.Ctap2Canonical);
            attestation.WriteStartMap(3);
            attestation.WriteTextString("fmt"); attestation.WriteTextString("none");
            attestation.WriteTextString("attStmt"); attestation.WriteStartMap(0); attestation.WriteEndMap();
            attestation.WriteTextString("authData");
            attestation.WriteByteString(AuthData(0x45, [.. new byte[16], 0, 32, .. _id, .. cose.Encode()]));
            attestation.WriteEndMap();
            return new
            {
                id = B64(_id), rawId = B64(_id), type = "public-key", extensions = new { }, clientExtensionResults = new { },
                response = new { attestationObject = B64(attestation.Encode()), clientDataJSON = B64(ClientData("webauthn.create", options, origin)), transports = new[] { "internal" } },
            };
        }

        /// <param name="flags">0x05 = presente e verificado (rosto/digital); 0x01 = so presente.</param>
        public object Get(JsonElement options, string origin = Origin, byte flags = 0x05, string? user = null)
        {
            var (auth, client) = (AuthData(flags), ClientData("webauthn.get", options, origin));
            var signature = _key.SignData([.. auth, .. SHA256.HashData(client)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            return new
            {
                id = B64(_id), rawId = B64(_id), type = "public-key", extensions = new { }, clientExtensionResults = new { },
                response = new { authenticatorData = B64(auth), clientDataJSON = B64(client), signature = B64(signature), userHandle = user ?? _user },
            };
        }
    }

    private HttpClient Client(string? token = null, string? origin = Origin)
    {
        var http = api.CreateClient();
        if (origin is not null)
        {
            http.DefaultRequestHeaders.Add("Origin", origin);
        }

        if (token is not null)
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private async Task<HttpClient> LoginAsync(string email, string password = Password)
    {
        var r = await Client().PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return Client((await Json(r)).GetProperty("accessToken").GetString());
    }

    private static async Task<(string Ticket, JsonElement Options)> ChallengeAsync(HttpClient http, string path)
    {
        var r = await http.PostAsJsonAsync(path, new { });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await Json(r);
        return (body.GetProperty("ticket").GetString()!, body.GetProperty("options"));
    }

    private static async Task<Device> EnableAsync(HttpClient http)
    {
        var device = new Device();
        var (ticket, options) = await ChallengeAsync(http, "/api/auth/passkeys/options");
        var r = await http.PostAsJsonAsync("/api/auth/passkeys", new { ticket, credential = device.Create(options), deviceName = "iPhone" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return device;
    }

    [Fact]
    public async Task Enable_Login_AndRemove()
    {
        var http = await LoginAsync("admin@corretora.test");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsJsonAsync("/api/auth/passkeys/options", new { })).StatusCode);
        var device = await EnableAsync(http);

        var (ticket, options) = await ChallengeAsync(Client(), "/api/auth/passkeys/login/options");
        Assert.Equal("required", options.GetProperty("userVerification").GetString());
        var body = new { ticket, credential = device.Get(options) };
        var ok = await Client().PostAsJsonAsync("/api/auth/passkeys/login", body);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var session = await Json(ok);
        Assert.Equal("admin@corretora.test", session.GetProperty("user").GetProperty("email").GetString());
        var me = Client(session.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await me.GetAsync("/api/auth/me")).StatusCode);

        // A mesma resposta nao entra duas vezes.
        Assert.Equal(HttpStatusCode.BadRequest, (await Client().PostAsJsonAsync("/api/auth/passkeys/login", body)).StatusCode);

        var mine = Assert.Single((await me.GetFromJsonAsync<JsonElement>("/api/auth/passkeys")).EnumerateArray());
        Assert.Equal("iPhone", mine.GetProperty("deviceName").GetString());
        Assert.NotEqual(JsonValueKind.Null, mine.GetProperty("lastUsedAt").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, (await me.DeleteAsync($"/api/auth/passkeys/{mine.GetProperty("id").GetGuid()}")).StatusCode);
        (ticket, options) = await ChallengeAsync(Client(), "/api/auth/passkeys/login/options");
        Assert.Equal(HttpStatusCode.NotFound, (await Client().PostAsJsonAsync("/api/auth/passkeys/login", new { ticket, credential = device.Get(options) })).StatusCode);
    }

    [Fact]
    public async Task Login_RefusesForgedAnswers()
    {
        var http = await LoginAsync("admin@corretora.test");
        var device = await EnableAsync(http);
        async Task<HttpStatusCode> Try(Func<JsonElement, object> answer, string? origin = Origin)
        {
            var (ticket, options) = await ChallengeAsync(Client(), "/api/auth/passkeys/login/options");
            return (await Client(origin: origin).PostAsJsonAsync("/api/auth/passkeys/login", new { ticket, credential = answer(options) })).StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await Try(o => device.Get(o, flags: 0x01))); // sem rosto/digital
        Assert.Equal(HttpStatusCode.BadRequest, await Try(o => device.Get(o, "https://golpe.test"))); // assinado em outro site
        Assert.Equal(HttpStatusCode.BadRequest, await Try(o => device.Get(o), "https://golpe.test"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(o => device.Get(o), "https://golpevitta.test"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(o => device.Get(o), null));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(o => device.Get(o, user: Base64Url.EncodeToString(Guid.NewGuid().ToByteArray())))); // conta de outro
        Assert.Equal(HttpStatusCode.BadRequest, await Try(_ => new { rawId = "%%%" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(_ => "nada"));
        Assert.Equal(HttpStatusCode.OK, await Try(o => device.Get(o)));

        // Desafio de ativar feito para uma pessoa nao serve para outra.
        var (mine, create) = await ChallengeAsync(http, "/api/auth/passkeys/options");
        var super = await LoginAsync("equipe@vitta.test");
        Assert.Equal(HttpStatusCode.BadRequest, (await super.PostAsJsonAsync("/api/auth/passkeys", new { ticket = mine, credential = new Device().Create(create) })).StatusCode);
    }

    [Fact]
    public async Task PasswordReset_AndDeactivation_CutTheDevice()
    {
        var admin = await LoginAsync("admin@corretora.test");
        var email = $"bia{Guid.NewGuid():N}@corretora.test";
        var created = await admin.PostAsJsonAsync("/api/users", new { name = "Bia", email, role = "Broker", temporaryPassword = "Provisoria1" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Json(created)).GetProperty("id").GetGuid();
        var bia = await LoginAsync(email, "Provisoria1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await bia.PostAsJsonAsync("/api/auth/passkeys/options", new { })).StatusCode); // antes, trocar a provisoria
        Assert.Equal(HttpStatusCode.NoContent, (await bia.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "Provisoria1", newPassword = Password })).StatusCode);
        bia = await LoginAsync(email);
        var device = await EnableAsync(bia);
        async Task<HttpStatusCode> Enter()
        {
            var (ticket, options) = await ChallengeAsync(Client(), "/api/auth/passkeys/login/options");
            return (await Client().PostAsJsonAsync("/api/auth/passkeys/login", new { ticket, credential = device.Get(options) })).StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Enter());
        await admin.PostAsJsonAsync($"/api/users/{id}/deactivate", new { });
        Assert.Equal(HttpStatusCode.NotFound, await Enter());
        await admin.PostAsJsonAsync($"/api/users/{id}/activate", new { });
        Assert.Equal(HttpStatusCode.OK, await Enter());
        await admin.PostAsJsonAsync($"/api/users/{id}/reset-password", new { temporaryPassword = "Provisoria2" });
        Assert.Equal(HttpStatusCode.NotFound, await Enter());
    }
}
