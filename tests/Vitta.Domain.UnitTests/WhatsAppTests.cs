using Vitta.Domain.Clients;
using Vitta.Domain.Social;

namespace Vitta.Domain.UnitTests;

/// <summary>WhatsApp do proprio corretor (#25): canal manual nos posts e aniversarios.</summary>
public class WhatsAppTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly SocialBrand Brand = new("ARG Corretora", "202012345", "#1d4ed8", null, null);

    private static SocialPost Post(params SocialChannel[] channels) =>
        SocialPost.Create(new SocialPostContent(SocialTopicKind.General, "Vida", null, "Título", null, "Legenda.", null, null), Now.AddHours(1), channels).Value;

    [Fact]
    public void WhatsAppOnly_ApprovesWithoutConnectedAccount_IsNeverPublishedByTheRobot_AndPublishesWhenSent()
    {
        var post = Post(SocialChannel.WhatsApp);
        Assert.True(post.Approve(null, Now, Brand, []).IsSuccess);
        Assert.Empty(post.DueTargets(Now.AddHours(2)));
        Assert.False(post.WhatsAppPending(Now));            // ainda nao e o dia/hora
        Assert.True(post.WhatsAppPending(Now.AddHours(2)));

        Assert.True(post.MarkWhatsAppSent(Now.AddHours(2)).IsSuccess);
        Assert.Equal(SocialPostStatus.Published, post.Status);
        Assert.False(post.WhatsAppPending(Now.AddHours(3)));
    }

    [Fact]
    public void Mixed_AutomaticChannelsDecideStatus_WhatsAppStaysPendingUntilSent()
    {
        var post = Post(SocialChannel.Facebook, SocialChannel.WhatsApp);
        Assert.Equal(SocialErrors.ChannelNotConnected, post.Approve(null, Now, Brand, []).Error);
        Assert.True(post.Approve(null, Now, Brand, [SocialChannel.Facebook]).IsSuccess);

        var due = Assert.Single(post.DueTargets(Now.AddHours(2)));
        Assert.Equal(SocialChannel.Facebook, due.Channel);
        post.StartPublishing(SocialChannel.Facebook, Now.AddHours(2));
        post.MarkPublished(SocialChannel.Facebook, "1", null, Now.AddHours(2));

        Assert.Equal(SocialPostStatus.Published, post.Status);
        Assert.True(post.WhatsAppPending(Now.AddHours(2)));
        Assert.True(post.MarkWhatsAppSent(Now.AddHours(3)).IsSuccess);
        Assert.False(post.WhatsAppPending(Now.AddHours(3)));
    }

    [Fact]
    public void SentOnlyByWhatsApp_CanBeReopened_ZeroingTheSend()
    {
        var post = Post(SocialChannel.WhatsApp);
        Assert.False(post.CanReopen);
        post.Approve(null, Now, Brand, []);
        post.MarkWhatsAppSent(Now.AddHours(2));
        Assert.True(post.CanReopen);

        Assert.True(post.Reopen().IsSuccess);

        Assert.Equal(SocialPostStatus.Draft, post.Status);
        Assert.Null(post.ApprovedAt);
        var target = Assert.Single(post.Targets);
        Assert.Equal(SocialTargetStatus.Pending, target.Status);
        Assert.Null(target.PublishedAt);
        Assert.True(post.IsEditable);
    }

    [Fact]
    public void PublishedOnFacebook_CannotBeReopened_ButCanBeDuplicated()
    {
        var post = Post(SocialChannel.Facebook, SocialChannel.WhatsApp);
        post.Approve(null, Now, Brand, [SocialChannel.Facebook]);
        post.StartPublishing(SocialChannel.Facebook, Now.AddHours(2));
        post.MarkPublished(SocialChannel.Facebook, "1", null, Now.AddHours(2));
        post.MarkWhatsAppSent(Now.AddHours(2));

        Assert.False(post.CanReopen);
        Assert.Equal(SocialErrors.CannotReopen, post.Reopen().Error);

        var copy = post.Duplicate(Now.AddDays(1)).Value;
        Assert.NotEqual(post.Id, copy.Id);
        Assert.Equal(SocialPostStatus.Draft, copy.Status);
        Assert.Equal(post.Caption, copy.Caption);
        Assert.Equal(post.Channels, copy.Channels);
        Assert.All(copy.Targets, t => Assert.Equal(SocialTargetStatus.Pending, t.Status));
    }

    [Fact]
    public void Draft_CannotBeSent()
    {
        var post = Post(SocialChannel.WhatsApp);
        Assert.Equal(SocialErrors.NotApproved, post.MarkWhatsAppSent(Now).Error);
    }

    [Fact]
    public void Birthdays_InRange_Age_LeapDay_AndMessage()
    {
        var birth = new DateOnly(1980, 2, 29);
        Assert.Equal(new DateOnly(2027, 2, 28), Birthdays.InYear(birth, 2027));
        Assert.Equal([new DateOnly(2026, 12, 20)], Birthdays.Between(new DateOnly(1990, 12, 20), new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 10)));
        Assert.Equal([new DateOnly(2027, 1, 5)], Birthdays.Between(new DateOnly(1990, 1, 5), new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 10)));
        Assert.Equal(36, Birthdays.AgeOn(new DateOnly(1990, 12, 20), new DateOnly(2026, 12, 20)));
        Assert.Equal(35, Birthdays.AgeOn(new DateOnly(1990, 12, 20), new DateOnly(2026, 12, 19)));
        Assert.Equal("Maria", Birthdays.FirstName("  MARIA da silva "));
        Assert.Equal("Oi Maria, 36 anos! ARG", Birthdays.Fill("Oi {nome}, {idade} anos! {CORRETORA}", "Maria", "ARG", 36));
    }

    [Fact]
    public void BirthdayMessage_DefaultWhenEmpty_AndLimited()
    {
        var s = SocialSettings.CreateDefault();
        Assert.Contains("{nome}", s.EffectiveBirthdayMessage);
        Assert.True(s.SetBirthdayMessage("Parabéns, {nome}!").IsSuccess);
        Assert.Equal("Parabéns, {nome}!", s.EffectiveBirthdayMessage);
        Assert.True(s.SetBirthdayMessage("  ").IsSuccess);
        Assert.Null(s.BirthdayMessage);
        Assert.True(s.SetBirthdayMessage(new string('x', 701)).IsFailure);
    }

    [Fact]
    public void Pick_IsStablePerClientAndYear_AndSpreadsAcrossClients()
    {
        var id = Guid.NewGuid();
        Assert.Equal(Birthdays.Pick(id, 2027, 6), Birthdays.Pick(id, 2027, 6));
        Assert.Equal(0, Birthdays.Pick(id, 2027, 1));
        var picks = Enumerable.Range(0, 200).Select(_ => Birthdays.Pick(Guid.NewGuid(), 2027, 6)).ToList();
        Assert.All(picks, p => Assert.InRange(p, 0, 5));
        Assert.True(picks.Distinct().Count() >= 5);
    }

    [Fact]
    public void BirthdayMessages_DefaultVariations_OrOwnMessage()
    {
        var s = SocialSettings.CreateDefault();
        Assert.Equal(6, s.BirthdayMessages.Count);
        Assert.All(s.BirthdayMessages, m => Assert.Contains("{nome}", m));
        Assert.True(s.SetBirthdayMessage("Oi {nome}").IsSuccess);
        Assert.Equal(["Oi {nome}"], s.BirthdayMessages);
    }
}
