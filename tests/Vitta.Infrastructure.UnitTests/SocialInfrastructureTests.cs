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

    private static PostArtSpec Spec(string headline = "Seguro de vida é um ato de amor por quem fica", string accent = "#0f6e5c", byte[]? logo = null,
        byte[]? photo = null) =>
        new(headline, "Proteção financeira para a sua família em qualquer fase da vida", "Seguro de vida",
            new SocialBrand("ARG Corretora de Seguros", "202012345", accent, "@argcorretora", null), logo, photo);

    [Theory]
    [InlineData(PostArtVariant.Feed, 1080, 1350, "#0f6e5c")]
    [InlineData(PostArtVariant.Google, 1200, 900, "#0f6e5c")]
    [InlineData(PostArtVariant.Link, 1200, 900, "#0f6e5c")]
    [InlineData(PostArtVariant.Link, 1200, 900, "#ffd400")]
    [InlineData(PostArtVariant.Feed, 1080, 1350, "#ffd400")] // cor clara: com foto o texto continua branco
    public void Renders_WithPhoto_CoveringTheBackground(PostArtVariant variant, int width, int height, string accent)
    {
        // VITTA_ART_PHOTO=/caminho/foto.jpg usa uma foto real (para olhar o resultado).
        var real = Environment.GetEnvironmentVariable("VITTA_ART_PHOTO");
        var photo = string.IsNullOrEmpty(real) ? PhotoJpg() : File.ReadAllBytes(real);

        var png = _renderer.Render(Spec(accent: accent, logo: LogoPng(), photo: photo), variant);

        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal(width, bitmap.Width);
        Assert.Equal(height, bitmap.Height);
        Assert.NotEqual(_renderer.Render(Spec(accent: accent, logo: LogoPng()), variant), png);
        Save(png, $"art-photo-{variant}-{accent.TrimStart('#')}");
    }

    [Fact]
    public void InvalidPhoto_FallsBackToColor()
    {
        var png = _renderer.Render(Spec(photo: [1, 2, 3]), PostArtVariant.Feed);

        Assert.NotNull(SKBitmap.Decode(png));
    }

    [Theory]
    [InlineData(PostArtVariant.Feed, 1080, 1350)]
    [InlineData(PostArtVariant.Google, 1200, 900)]
    [InlineData(PostArtVariant.Link, 1200, 900)]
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

    [Theory]
    [InlineData(PostArtVariant.Feed, 0.5)]
    [InlineData(PostArtVariant.Google, 0.35)]
    [InlineData(PostArtVariant.Link, 0.4)]
    public void Photo_StaysClean_InMostOfTheArt(PostArtVariant variant, double clean)
    {
        using var red = new SKBitmap(800, 600);
        red.Erase(SKColors.Red);
        using var encoded = red.Encode(SKEncodedImageFormat.Png, 100);

        using var art = SKBitmap.Decode(_renderer.Render(Spec(photo: encoded.ToArray()), variant));

        // Sem camada de cor por cima da foto, ate a altura onde comeca o painel do texto.
        for (var y = 5; y < art.Height * clean; y += 20)
        {
            Assert.Equal(SKColors.Red, art.GetPixel(art.Width - 10, y));
        }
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

    [Fact]
    public void LogoContent_CutsWhiteMarginAndInnerFrame_AndUsesTheFrameColorOnTheCard()
    {
        // Logo de 600x400: margem branca, quadro creme e o desenho (200x100) no meio.
        using var bmp = new SKBitmap(600, 400);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.White);
            using var frame = new SKPaint { Color = SKColor.Parse("#ece6d6") };
            c.DrawRect(100, 80, 400, 240, frame);
            using var ink = new SKPaint { Color = SKColor.Parse("#0f6e5c") };
            c.DrawRect(200, 150, 200, 100, ink);
        }

        var (area, background) = PostArtRenderer.LogoContent(bmp);

        Assert.InRange(area.Width, 200, 220);
        Assert.InRange(area.Height, 100, 115);
        Assert.Equal(SKColor.Parse("#ece6d6"), background);
    }

    [Fact]
    public void LogoContent_TransparentLogo_KeepsWhiteCard()
    {
        using var bmp = SKBitmap.Decode(LogoPng());

        var (area, background) = PostArtRenderer.LogoContent(bmp);

        Assert.Null(background);
        Assert.InRange(area.Width, 380, 400); // o desenho ocupa a largura toda: nada a cortar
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

    /// <summary>"Foto" de paisagem (ceu, sol e grama) em JPG.</summary>
    private static byte[] PhotoJpg()
    {
        using var surface = SKSurface.Create(new SKImageInfo(1600, 1067));
        var c = surface.Canvas;
        using (var sky = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 700), [SKColor.Parse("#7fb8e6"), SKColor.Parse("#f3d9a4")], SKShaderTileMode.Clamp) })
        {
            c.DrawRect(0, 0, 1600, 1067, sky);
        }

        using var sun = new SKPaint { Color = SKColor.Parse("#ffcf5a"), IsAntialias = true };
        c.DrawCircle(1150, 330, 120, sun);
        using var grass = new SKPaint { Color = SKColor.Parse("#4f8a3c"), IsAntialias = true };
        c.DrawRect(0, 700, 1600, 367, grass);
        using var image = surface.Snapshot();
        return image.Encode(SKEncodedImageFormat.Jpeg, 85).ToArray();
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

public class PexelsPhotoServiceTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private const string PhotoJson = """
        {"id": 3807517, "width": 4000, "height": 6000, "url": "https://www.pexels.com/photo/familia-3807517/",
         "photographer": "Ana Souza", "photographer_url": "https://www.pexels.com/@ana", "alt": "Família no parque",
         "src": {"large2x": "https://images.pexels.com/photos/3807517/a.jpeg?w=1880", "large": "https://images.pexels.com/photos/3807517/a.jpeg?h=650",
                 "medium": "https://images.pexels.com/photos/3807517/a.jpeg?h=350", "small": "https://images.pexels.com/photos/3807517/a.jpeg?h=130"}}
        """;

    private static readonly SocialOptions WithKey = new() { Photos = new SocialOptions.PhotoOptions { PexelsApiKey = "chave-pexels" } };

    private static HttpResponseMessage Json(string body, System.Net.HttpStatusCode status = System.Net.HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Search_SendsKeyAndLocale_AndMapsPhotos()
    {
        var handler = new FakeHandler(_ => Json($$"""{"page": 1, "photos": [{{PhotoJson}}, {"id": 0}]}"""));
        var service = new PexelsPhotoService(new HttpClient(handler), WithKey);

        var photos = await service.SearchAsync("família no parque", 1, 6, "pt-BR");

        var photo = Assert.Single(photos);
        Assert.Equal("pexels:3807517", photo.Ref);
        Assert.Equal("Ana Souza", photo.Photographer);
        Assert.Contains("h=350", photo.ThumbUrl);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("chave-pexels", call.Headers.GetValues("Authorization").Single());
        Assert.Contains("query=fam%C3%ADlia%20no%20parque", call.RequestUri!.AbsoluteUri);
        Assert.Contains("locale=pt-BR", call.RequestUri!.Query);
        Assert.Contains("per_page=6", call.RequestUri!.Query);
    }

    [Fact]
    public async Task Download_FetchesByIdThenTheLargeImage()
    {
        var handler = new FakeHandler(r => r.RequestUri!.Host == "api.pexels.com"
            ? Json(PhotoJson)
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([0xFF, 0xD8, 0xFF, 1, 2, 3]) });
        var service = new PexelsPhotoService(new HttpClient(handler), WithKey);

        var file = await service.DownloadAsync("pexels:3807517");

        Assert.NotNull(file);
        Assert.Equal(6, file.Data.Length);
        Assert.Equal("https://www.pexels.com/photo/familia-3807517/", file.Photo.PageUrl);
        Assert.Equal("/v1/photos/3807517", handler.Calls[0].RequestUri!.AbsolutePath);
        Assert.Contains("w=1880", handler.Calls[1].RequestUri!.Query);
    }

    [Theory]
    [InlineData("pexels:abc")]
    [InlineData("pexels:-1")]
    [InlineData("unsplash:123")]
    [InlineData("https://evil.test/a.jpg")]
    public async Task Download_RejectsUnknownRefs_WithoutCalling(string photoRef)
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("nao deveria chamar"));

        Assert.Null(await new PexelsPhotoService(new HttpClient(handler), WithKey).DownloadAsync(photoRef));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Download_RefusesImagesOutsidePexels()
    {
        var json = PhotoJson.Replace("https://images.pexels.com/photos/3807517/a.jpeg?w=1880", "https://evil.test/a.jpg");
        var handler = new FakeHandler(_ => Json(json));

        Assert.Null(await new PexelsPhotoService(new HttpClient(handler), WithKey).DownloadAsync("pexels:3807517"));
        Assert.Single(handler.Calls);
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.Unauthorized, "chave")]
    [InlineData(System.Net.HttpStatusCode.TooManyRequests, "limite")]
    [InlineData(System.Net.HttpStatusCode.InternalServerError, "500")]
    public async Task Errors_BecomeStockPhotoException(System.Net.HttpStatusCode status, string message)
    {
        var service = new PexelsPhotoService(new HttpClient(new FakeHandler(_ => Json("{}", status))), WithKey);

        var ex = await Assert.ThrowsAsync<StockPhotoException>(() => service.SearchAsync("family", 1, 6, null));
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public async Task WithoutKey_IsDisabled_AndDoesNothing()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("nao deveria chamar"));
        var service = new PexelsPhotoService(new HttpClient(handler), new SocialOptions());

        Assert.False(service.IsEnabled);
        Assert.Empty(await service.SearchAsync("family", 1, 6, null));
        Assert.Null(await service.DownloadAsync("pexels:1"));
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

public class PixabayPhotoServiceTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private const string HitJson = """
        {"id": 195893, "pageURL": "https://pixabay.com/en/blossom-bloom-flower-195893/", "tags": "família, parque",
         "previewURL": "https://cdn.pixabay.com/photo/2013/10/15/09/12/flower-195893_150.jpg",
         "webformatURL": "https://pixabay.com/get/35bbf209e13e39d2_640.jpg",
         "largeImageURL": "https://pixabay.com/get/ed6a99fd0a76647_1280.jpg",
         "imageWidth": 4000, "imageHeight": 2250, "user_id": 48777, "user": "Josch13"}
        """;

    private static readonly SocialOptions WithKey = new() { Photos = new SocialOptions.PhotoOptions { PixabayApiKey = "chave-pixabay" } };

    /// <summary>O servico guarda os links das buscas (estatico): cada teste de download usa um id proprio.</summary>
    private static string Hit(long id) => HitJson.Replace("195893", id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static HttpResponseMessage Json(string body, System.Net.HttpStatusCode status = System.Net.HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Search_SendsKeyAndLanguage_AndMapsPhotos()
    {
        var handler = new FakeHandler(_ => Json($$"""{"total": 2, "totalHits": 2, "hits": [{{HitJson}}, {"id": 0}]}"""));
        var service = new PixabayPhotoService(new HttpClient(handler), WithKey);

        var photos = await service.SearchAsync("família no parque", 1, 6, "pt-BR");

        var photo = Assert.Single(photos);
        Assert.Equal("pixabay:195893", photo.Ref);
        Assert.Equal("Josch13", photo.Photographer);
        Assert.Equal("https://pixabay.com/users/Josch13-48777/", photo.PhotographerUrl);
        Assert.EndsWith("_640.jpg", photo.ThumbUrl);
        var query = Assert.Single(handler.Calls).RequestUri!.Query;
        Assert.Contains("key=chave-pixabay", query);
        Assert.Contains("lang=pt", query);
        Assert.Contains("safesearch=true", query);
        Assert.Contains("per_page=6", query);
    }

    [Fact]
    public async Task Search_Repeated_UsesTheSavedAnswer_InsteadOfAskingPixabayAgain()
    {
        // O Pixabay recusa (429) a mesma busca repetida em pouco tempo e pede para guardar as respostas.
        var handler = new FakeHandler(_ => Json($$"""{"total": 1, "totalHits": 1, "hits": [{{HitJson}}]}"""));
        var cache = new PixabayResponseCache();

        var first = await new PixabayPhotoService(new HttpClient(handler), WithKey, cache).SearchAsync("seguro de vida", 1, 6, "pt-BR");
        var again = await new PixabayPhotoService(new HttpClient(handler), WithKey, cache).SearchAsync("seguro de vida", 1, 6, "pt-BR");

        Assert.Single(handler.Calls);
        Assert.Equal(first.Single().Ref, again.Single().Ref);
    }

    [Fact]
    public async Task Download_AfterSearch_ReusesTheLink_WithoutAskingTheIdAgain()
    {
        var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/api/"
            ? Json($$"""{"totalHits": 1, "hits": [{{Hit(700002)}}]}""")
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([9]) });
        var service = new PixabayPhotoService(new HttpClient(handler), WithKey);

        await service.SearchAsync("birthday cake", 1, 6, null);
        var file = await service.DownloadAsync("pixabay:700002");

        Assert.Equal([9], file!.Data);
        Assert.Equal(2, handler.Calls.Count); // busca + imagem
        Assert.EndsWith("_1280.jpg", handler.Calls[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Download_FetchesByIdThenTheLargeImage_AndRejectsOtherHosts()
    {
        var handler = new FakeHandler(r => r.RequestUri!.Host == "pixabay.com" && r.RequestUri.AbsolutePath == "/api/"
            ? Json($$"""{"totalHits": 1, "hits": [{{Hit(700001)}}]}""")
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        var service = new PixabayPhotoService(new HttpClient(handler), WithKey);

        var file = await service.DownloadAsync("pixabay:700001");

        Assert.NotNull(file);
        Assert.Equal([1, 2, 3], file!.Data);
        Assert.Contains("id=700001", handler.Calls[0].RequestUri!.Query);
        Assert.EndsWith("_1280.jpg", handler.Calls[1].RequestUri!.AbsoluteUri);
        Assert.Null(await service.DownloadAsync("pexels:1"));
        Assert.Null(await service.DownloadAsync("pixabay:abc"));
        Assert.False(PixabayPhotoService.IsPixabayImage("https://evil.com/pixabay.com.jpg"));
        Assert.False(PixabayPhotoService.IsPixabayImage("http://pixabay.com/get/x.jpg"));
    }

    [Fact]
    public async Task InvalidKey_Throws_MissingPhoto_ReturnsNull()
    {
        var bad = new PixabayPhotoService(new HttpClient(new FakeHandler(_ =>
            new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("[ERROR 400] Invalid or missing API key") })), WithKey);
        var ex = await Assert.ThrowsAsync<Vitta.Application.Abstractions.Social.StockPhotoException>(() => bad.SearchAsync("vida", 1, 6, null));
        Assert.Contains("chave", ex.Message);

        var gone = new PixabayPhotoService(new HttpClient(new FakeHandler(_ =>
            new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("[ERROR 400] \"id\" is out of valid range.") })), WithKey);
        Assert.Null(await gone.DownloadAsync("pixabay:999"));
    }

    [Fact]
    public async Task Router_PrefersPixabay_ButDownloadsOldPexelsPhotos()
    {
        var both = new SocialOptions { Photos = new SocialOptions.PhotoOptions { PixabayApiKey = "a", PexelsApiKey = "b" } };
        var handler = new FakeHandler(r => r.RequestUri!.Host == "pixabay.com" ? Json("""{"totalHits": 0, "hits": []}""") : Json("""{"photos": []}"""));
        var http = new HttpClient(handler);
        var router = new StockPhotoRouter(new PixabayPhotoService(http, both), new PexelsPhotoService(http, both));

        Assert.Equal("Pixabay", router.ProviderName);
        Assert.Equal("Pixabay", both.Photos.Provider);
        await router.SearchAsync("vida", 1, 6, null);
        Assert.Equal("pixabay.com", handler.Calls[^1].RequestUri!.Host);
        await router.DownloadAsync("pexels:5");
        Assert.Equal("api.pexels.com", handler.Calls[^1].RequestUri!.Host);

        var none = new SocialOptions();
        var off = new StockPhotoRouter(new PixabayPhotoService(http, none), new PexelsPhotoService(http, none));
        Assert.False(off.IsEnabled);
        Assert.Null(off.ProviderName);
        Assert.Empty(await off.SearchAsync("vida", 1, 6, null));
    }
}
