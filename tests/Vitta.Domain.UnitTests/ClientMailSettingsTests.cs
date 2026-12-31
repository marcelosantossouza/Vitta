using Vitta.Domain.Clients;
using Vitta.Domain.Settings;

namespace Vitta.Domain.UnitTests;

public class ClientMailSettingsTests
{
    private static ClientMailSettings All()
    {
        var s = ClientMailSettings.CreateDefault();
        Assert.True(s.Update(true, true, true, null, null, new TimeOnly(9, 0)).IsSuccess);
        return s;
    }

    [Fact]
    public void Default_IsOff() => Assert.Empty(ClientMailSettings.CreateDefault().DueAt(new DateTime(2027, 12, 25, 10, 0, 0)));

    [Fact]
    public void OnlyBetweenSendAtAndNight()
    {
        var s = All();
        Assert.Empty(s.DueAt(new DateTime(2027, 5, 3, 8, 59, 0)));
        Assert.Single(s.DueAt(new DateTime(2027, 5, 3, 9, 0, 0)));
        Assert.Empty(s.DueAt(new DateTime(2027, 5, 3, 21, 0, 0)));
    }

    [Theory]
    [InlineData(2027, 12, 23, null, 0)]
    [InlineData(2027, 12, 24, MessageOccasion.Christmas, 2027)]
    [InlineData(2027, 12, 25, MessageOccasion.Christmas, 2027)]
    [InlineData(2027, 12, 26, null, 0)]
    [InlineData(2027, 12, 31, MessageOccasion.NewYear, 2028)]
    [InlineData(2028, 1, 1, MessageOccasion.NewYear, 2028)]
    [InlineData(2028, 1, 2, null, 0)]
    public void Holidays_HaveTwoDays_AndNewYearBelongsToTheComingYear(int y, int m, int d, MessageOccasion? occasion, int year)
    {
        var holiday = All().DueAt(new DateTime(y, m, d, 10, 0, 0)).Where(x => x.Occasion != MessageOccasion.Birthday).ToList();
        if (occasion is null)
        {
            Assert.Empty(holiday);
        }
        else
        {
            Assert.Equal(new DueOccasion(occasion.Value, year), Assert.Single(holiday));
        }
    }

    [Fact]
    public void NewYearOff_StaysOffOnBothDays()
    {
        var s = ClientMailSettings.CreateDefault();
        s.Update(false, true, false, null, null, new TimeOnly(9, 0));
        Assert.Empty(s.DueAt(new DateTime(2027, 12, 31, 10, 0, 0)));
        Assert.Empty(s.DueAt(new DateTime(2028, 1, 1, 10, 0, 0)));
    }

    [Fact]
    public void Update_RejectsNightTimeAndLongMessage_AndStandardTextIsNotStored()
    {
        var s = ClientMailSettings.CreateDefault();
        Assert.True(s.Update(true, true, true, null, null, new TimeOnly(3, 0)).IsFailure);
        Assert.True(s.Update(true, true, true, new string('x', 701), null, new TimeOnly(9, 0)).IsFailure);
        Assert.True(s.Update(true, true, true, ClientMailSettings.DefaultChristmasMessage, " ", new TimeOnly(9, 0)).IsSuccess);
        Assert.Null(s.ChristmasMessage);
        Assert.Null(s.NewYearMessage);
    }
}
