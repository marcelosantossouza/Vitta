using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Social;
using Vitta.Infrastructure.Social;

namespace Vitta.Infrastructure.UnitTests;

public class SecretProtectorTests
{
    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static AesGcmSecretProtector Protector(string? key) =>
        new(Options.Create(new SocialOptions { TokenKey = key }));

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
