using Vitta.Domain.Settings;

namespace Vitta.Domain.UnitTests;

public class BrandColorsTests
{
    [Fact]
    public void Suggestions_AreReadableWithWhiteText_AndDontLookLikeVitta()
    {
        Assert.All(BrandColors.Suggestions, s =>
        {
            Assert.True(BrandColors.ContrastWithWhite(s.Hex) >= BrandColors.GoodContrast, $"{s.Name} {s.Hex}");
            Assert.False(BrandColors.LooksLikeVitta(s.Hex), $"{s.Name} {s.Hex}");
        });
        Assert.NotEqual(BrandColors.VittaGreen, BrandColors.Default);
        Assert.True(BrandColors.LooksLikeVitta("#10705e"));
    }

    [Theory]
    [InlineData("#ffffff")]
    [InlineData("#ffd54f")]
    [InlineData("azul")]
    public void Normalize_RejectsInvalidOrTooLight(string color) => Assert.True(BrandColors.Normalize(color).IsFailure);

    [Fact]
    public void SetBrand_SavesColor_AndMarksChosen()
    {
        var site = BrokerSite.CreateDefault();
        Assert.Equal(BrandColors.Default, site.AccentColor);
        Assert.Null(site.BrandChosenAt);

        Assert.True(site.SetBrand("#6D28D9", DateTimeOffset.UtcNow).IsSuccess);
        Assert.Equal("#6d28d9", site.AccentColor);
        Assert.NotNull(site.BrandChosenAt);
        Assert.Equal("Brand.LowContrast", site.SetBrand("#fafafa", DateTimeOffset.UtcNow).Error.Code);
    }

    [Fact]
    public void Keep_StopsAsking_WithoutChangingTheColor()
    {
        var site = BrokerSite.CreateDefault();
        site.KeepBrand(DateTimeOffset.UtcNow);
        Assert.Equal(BrandColors.Default, site.AccentColor);
        Assert.NotNull(site.BrandChosenAt);
    }
}
