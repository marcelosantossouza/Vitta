using System.Text;
using Vitta.Application.Features.Social;

namespace Vitta.Application.UnitTests;

public class IcsWriterTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Escape_SpecialCharacters() =>
        Assert.Equal("a\\\\b\\; c\\, d\\ne", IcsWriter.Escape("a\\b; c, d\r\ne"));

    [Fact]
    public void LongLines_FoldAt75Bytes_WithoutBreakingCharacters_AndUnfoldBack()
    {
        var title = string.Concat(Enumerable.Repeat("Parabéns 🎂 ação ", 12)).Trim();
        var ics = new IcsWriter("Vitta", Now);
        ics.AllDay("x", new DateOnly(2027, 3, 1), title, "d", "https://vitta.test/redes");
        var text = ics.ToString();

        Assert.All(text.Split("\r\n"), l => Assert.True(Encoding.UTF8.GetByteCount(l) <= 75, l));
        Assert.DoesNotContain('\uFFFD', text);
        Assert.Contains("SUMMARY:" + title + "\r\n", text.Replace("\r\n ", string.Empty));
        Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty)); // so CRLF
        Assert.EndsWith("END:VCALENDAR\r\n", text);
    }

    [Fact]
    public void AllDay_EndsNextDay_AndTimed_IsUtc()
    {
        var ics = new IcsWriter("Vitta", Now);
        ics.AllDay("a", new DateOnly(2027, 12, 31), "t", "d", null);
        ics.Timed("b", new DateTimeOffset(2027, 5, 1, 10, 0, 0, TimeSpan.FromHours(-3)), TimeSpan.FromMinutes(15), "t", "d", null);
        var text = ics.ToString();
        Assert.Contains("DTSTART;VALUE=DATE:20271231\r\nDTEND;VALUE=DATE:20280101\r\n", text);
        Assert.Contains("DTSTART:20270501T130000Z\r\nDTEND:20270501T131500Z\r\n", text);
    }
}
