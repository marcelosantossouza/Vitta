using System.Security.Cryptography;
using SkiaSharp;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Social;
using Vitta.Infrastructure.Social;

namespace Vitta.Infrastructure.UnitTests;

public class SecretProtectorTests
{
    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static AesGcmSecretProtector Protector(string? key) =>
        new(new SocialOptions { TokenKey = key });

    [Fact]
    public void RoundTrip_AndDifferentCiphertextEachTime()
    {
        var p = Protector(NewKey());

        var a = p.Protect("EAAB-token-secreto");
        var b = p.Protect("EAAB-token-secreto");

        Assert.StartsWith("v1.", a);
        Assert.NotEqual(a, b);
        Assert.DoesNotContain("token-secreto", a);
        Assert.Equal("EAAB-token-secreto", p.Unprotect(a));
    }

    [Fact]
    public void TamperedText_Fails()
    {
        var p = Protector(NewKey());
        var text = p.Protect("segredo");
        var tampered = text[..^3] + (text[^3] == 'A' ? 'B' : 'A') + text[^2..];

        Assert.Throws<SecretProtectionException>(() => p.Unprotect(tampered));
    }

    [Fact]
    public void OtherKey_Fails()
    {
        var text = Protector(NewKey()).Protect("segredo");

        Assert.Throws<SecretProtectionException>(() => Protector(NewKey()).Unprotect(text));
    }

    [Fact]
    public void WithoutKey_IsNotConfigured_AndRefuses()
    {
        var p = Protector(null);

        Assert.False(p.IsConfigured);
        Assert.Throws<SecretProtectionException>(() => p.Protect("x"));
        Assert.False(p.Verify("x", "y"));
    }

    [Fact]
    public void InvalidKey_FailsAtStartup() =>
        Assert.Throws<InvalidOperationException>(() => Protector(Convert.ToBase64String(new byte[16])));

    [Fact]
    public void Signature_Verifies_OnlyForSameData()
    {
        var p = Protector(NewKey());
        var sig = p.Sign("post:1:feed:2");

        Assert.True(p.Verify("post:1:feed:2", sig));
        Assert.False(p.Verify("post:1:feed:3", sig));
        Assert.False(p.Verify("post:1:feed:2", sig[..^1] + "x"));
    }
}

public class PostArtRendererTests
{
    private readonly PostArtRenderer _renderer = new();

    private static PostArtSpec Spec(string headline = "Seguro de vida é um ato de amor por quem fica", string accent = "#0f6e5c", byte[]? logo = null) =>
        new(headline, "Proteção financeira para a sua família em qualquer fase da vida", "Seguro de vida",
            new SocialBrand("ARG Corretora de Seguros", "202012345", accent, "@argcorretora", null), logo);

    [Theory]
    [InlineData(PostArtVariant.Feed, 1080, 1350)]
    [InlineData(PostArtVariant.Google, 1200, 900)]
    public void Renders_Png_InVariantSize(PostArtVariant variant, int width, int height)
    {
        var png = _renderer.Render(Spec(), variant);

        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal(width, bitmap.Width);
        Assert.Equal(height, bitmap.Height);
        Save(png, $"art-{variant}");
    }

    [Theory]
    [InlineData("#ffd400")] // amarelo: texto escuro
    [InlineData("#ffffff")]
    [InlineData("#111111")]
    [InlineData("cor-invalida")]
    public void Renders_AnyColor(string accent)
    {
        var png = _renderer.Render(Spec(accent: accent), PostArtVariant.Feed);

        Assert.True(png.Length > 1000);
        Save(png, $"art-{accent.TrimStart('#')}");
    }

    [Fact]
    public void Renders_VeryLongHeadline_AndLogo()
    {
        var logo = LogoPng();
        var headline = string.Join(' ', Enumerable.Repeat("Planejamento sucessório", 8)) + " Pneumoultramicroscopicossilicovulcanoconiótico";

        var png = _renderer.Render(Spec(headline, logo: logo), PostArtVariant.Feed);

        Assert.NotNull(SKBitmap.Decode(png));
        Save(png, "art-long-logo");
    }

    [Fact]
    public void Luminance_PicksTextColor()
    {
        Assert.True(PostArtRenderer.Luminance(SKColor.Parse("#ffd400")) > 0.55);
        Assert.True(PostArtRenderer.Luminance(SKColor.Parse("#0f6e5c")) < 0.55);
    }

    private static byte[] LogoPng()
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 120));
        surface.Canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = SKColor.Parse("#c2410c"), IsAntialias = true };
        surface.Canvas.DrawRoundRect(new SKRect(0, 0, 120, 120), 24, 24, paint);
        surface.Canvas.DrawRect(140, 40, 260, 40, paint);
        using var image = surface.Snapshot();
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>VITTA_ART_DIR=/caminho dotnet test ... grava as artes para olhar.</summary>
    private static void Save(byte[] png, string name)
    {
        var dir = Environment.GetEnvironmentVariable("VITTA_ART_DIR");
        if (!string.IsNullOrEmpty(dir))
        {
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), png);
        }
    }
}

public class SocialHttpClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, (System.Net.HttpStatusCode Status, string Body)> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request, request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            var (status, body) = respond(request);
            return new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    private static readonly SocialOptions Options = new()
    {
        Meta = new SocialOptions.MetaOptions { AppId = "123", AppSecret = "segredo" },
        Google = new SocialOptions.GoogleOptions { ClientId = "cid", ClientSecret = "csecret" },
    };

    [Fact]
    public async Task Meta_InstagramTwoSteps_SendsAppSecretProof()
    {
        var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath.EndsWith("/media")
            ? (System.Net.HttpStatusCode.OK, """{"id":"c1"}""")
            : r.RequestUri.AbsolutePath.EndsWith("/media_publish") ? (System.Net.HttpStatusCode.OK, """{"id":"m1"}""")
            : (System.Net.HttpStatusCode.OK, """{"permalink":"https://instagram.com/p/x"}"""));
        var client = new MetaGraphClient(new HttpClient(handler), Options);

        var container = await client.CreateInstagramContainerAsync("ig1", "tok", "https://img/x.png", "legenda", default);
        var post = await client.PublishInstagramContainerAsync("ig1", "tok", container, default);

        Assert.Equal("c1", container);
        Assert.Equal("m1", post.ExternalId);
        Assert.Equal("https://instagram.com/p/x", post.Permalink);
        Assert.Contains("image_url=https%3A%2F%2Fimg%2Fx.png", handler.Calls[0].Body);
        Assert.Contains("appsecret_proof=", handler.Calls[0].Body);
        Assert.Contains("creation_id=c1", handler.Calls[1].Body);
    }

    [Theory]
    [InlineData(400, """{"error":{"message":"Invalid OAuth access token","code":190}}""", false, true)]
    [InlineData(400, """{"error":{"message":"Limite","code":4}}""", true, false)]
    [InlineData(400, """{"error":{"message":"Media not ready","code":9007}}""", true, false)]
    [InlineData(400, """{"error":{"message":"Imagem inválida","code":100}}""", false, false)]
    [InlineData(500, """{"error":{"message":"Erro interno","code":2}}""", true, false)]
    public async Task Meta_Errors_AreClassified(int status, string body, bool retryable, bool authExpired)
    {
        var client = new MetaGraphClient(new HttpClient(new FakeHandler(_ => ((System.Net.HttpStatusCode)status, body))), Options);

        var ex = await Assert.ThrowsAsync<SocialApiException>(() => client.PublishFacebookPhotoAsync("p1", "tok", "u", "m", default));

        Assert.Equal(retryable, ex.Retryable);
        Assert.Equal(authExpired, ex.AuthExpired);
    }

    [Fact]
    public void Meta_AuthorizeUrl_HasScopesAndState()
    {
        var url = new MetaGraphClient(new HttpClient(), Options).AuthorizeUrl("st@te", "https://vitta.test/cb");

        Assert.Contains("client_id=123", url);
        Assert.Contains("state=st%40te", url);
        Assert.Contains("instagram_content_publish", url);
        Assert.Contains("redirect_uri=https%3A%2F%2Fvitta.test%2Fcb", url);
    }

    [Fact]
    public async Task Google_LocalPost_UsesAccountAndLocation()
    {
        var handler = new FakeHandler(_ => (System.Net.HttpStatusCode.OK, """{"name":"accounts/1/locations/2/localPosts/9","searchUrl":"https://g.co/x"}"""));
        var client = new GoogleBusinessClient(new HttpClient(handler), Options);

        var post = await client.CreateLocalPostAsync("tok", "accounts/1", "locations/2", "Resumo", "https://img/g.png", "https://site/simular", default);

        Assert.Equal("https://mybusiness.googleapis.com/v4/accounts/1/locations/2/localPosts", handler.Calls[0].Request.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Calls[0].Request.Headers.Authorization!.Scheme);
        Assert.Contains("\"sourceUrl\":\"https://img/g.png\"", handler.Calls[0].Body);
        Assert.Contains("LEARN_MORE", handler.Calls[0].Body);
        Assert.Equal("https://g.co/x", post.Permalink);
    }

    [Fact]
    public async Task Google_InvalidGrant_MeansReconnect()
    {
        var client = new GoogleBusinessClient(new HttpClient(new FakeHandler(_ =>
            (System.Net.HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Token has been expired or revoked."}"""))), Options);

        var ex = await Assert.ThrowsAsync<SocialApiException>(() => client.RefreshAsync("r", default));

        Assert.True(ex.AuthExpired);
    }

    [Fact]
    public async Task Google_ListsLocationsOfAllAccounts()
    {
        var handler = new FakeHandler(r => r.RequestUri!.Host.StartsWith("mybusinessaccountmanagement")
            ? (System.Net.HttpStatusCode.OK, """{"accounts":[{"name":"accounts/1"}]}""")
            : (System.Net.HttpStatusCode.OK, """{"locations":[{"name":"locations/2","title":"ARG","storefrontAddress":{"addressLines":["Rua A, 1"],"locality":"Rio"}}]}"""));
        var list = await new GoogleBusinessClient(new HttpClient(handler), Options).ListLocationsAsync("tok", default);

        var l = Assert.Single(list);
        Assert.Equal(("accounts/1", "locations/2", "ARG", "Rua A, 1 · Rio"), (l.AccountName, l.LocationName, l.Title, l.Address));
    }
}
