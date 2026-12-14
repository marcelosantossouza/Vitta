using Vitta.Domain.Social;

namespace Vitta.Domain.UnitTests;

public class SocialPostTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly SocialBrand Brand = new("ARG Corretora", "202012345", "#0f6e5c", "@argcorretora", "https://arg.exemplo");
    private static readonly SocialChannel[] All = [SocialChannel.Facebook, SocialChannel.Instagram, SocialChannel.GoogleBusiness];

    private static SocialPostContent Content(string headline = "Seguro de vida é para quem fica", string caption = "Texto do post.") =>
        new(SocialTopicKind.InsuranceType, "Seguro de vida", null, headline, "Proteção para a família", caption, "Resumo Google", ["seguro", "#vida"]);

    private static SocialPost Draft(DateTimeOffset? at = null, SocialChannel[]? channels = null) =>
        SocialPost.Create(Content(), at ?? Now.AddDays(1), channels ?? All).Value;

    [Fact]
    public void Create_StartsAsDraft_WithOneTargetPerChannel()
    {
        var post = Draft();

        Assert.Equal(SocialPostStatus.Draft, post.Status);
        Assert.Equal(All, post.Channels);
        Assert.All(post.Targets, t => Assert.Equal(SocialTargetStatus.Pending, t.Status));
        Assert.Equal(["#seguro", "#vida"], post.Hashtags);
    }

    [Theory]
    [InlineData("", "texto")]
    [InlineData("título", "  ")]
    public void Create_RequiresHeadlineAndCaption(string headline, string caption) =>
        Assert.True(SocialPost.Create(Content(headline, caption), Now, All).IsFailure);

    [Fact]
    public void Create_RequiresAChannel() =>
        Assert.Equal(SocialErrors.ChannelsRequired, SocialPost.Create(Content(), Now, []).Error);

    [Fact]
    public void Create_TruncatesLongTexts()
    {
        var post = SocialPost.Create(Content(new string('a', 200), new string('b', 5000)), Now, All).Value;

        Assert.Equal(SocialText.HeadlineMax, post.Headline.Length);
        Assert.Equal(SocialText.CaptionMax, post.Caption.Length);
    }

    [Fact]
    public void Approve_RequiresSusep()
    {
        var result = Draft().Approve(Guid.NewGuid(), Now, Brand with { Susep = null }, All);

        Assert.Equal(SocialErrors.SusepRequired, result.Error);
    }

    [Fact]
    public void Approve_RequiresConnectedChannels() =>
        Assert.Equal(SocialErrors.ChannelNotConnected, Draft().Approve(null, Now, Brand, [SocialChannel.Facebook]).Error);

    [Fact]
    public void Approve_RejectsPastSchedule() =>
        Assert.Equal(SocialErrors.ScheduledInPast, Draft(Now.AddHours(-1)).Approve(null, Now, Brand, All).Error);

    [Fact]
    public void EditingApprovedPost_ReturnsToDraft()
    {
        var post = Draft();
        post.Approve(Guid.NewGuid(), Now, Brand, All);

        post.Edit(Content("Outro título"), post.ScheduledFor, All);

        Assert.Equal(SocialPostStatus.Draft, post.Status);
        Assert.Null(post.ApprovedAt);
        Assert.Equal(2, post.ArtVersion);
    }

    [Fact]
    public void SettingPhoto_ChangesArt_AndApprovedPostReturnsToDraft()
    {
        var post = Draft();
        post.Approve(Guid.NewGuid(), Now, Brand, All);

        Assert.True(post.SetPhoto("pexels:123", "Ana Souza", "https://www.pexels.com/photo/123/").IsSuccess);

        Assert.True(post.HasPhoto);
        Assert.Equal("Ana Souza", post.PhotoCredit);
        Assert.Equal(SocialPostStatus.Draft, post.Status);
        Assert.Null(post.ApprovedAt);
        Assert.Equal(2, post.ArtVersion);
    }

    [Fact]
    public void RemovingPhoto_ChangesArt_OnlyWhenThereWasOne()
    {
        var post = Draft();
        Assert.True(post.RemovePhoto().IsSuccess);
        Assert.Equal(1, post.ArtVersion);

        post.SetPhoto("pexels:1", null, null);
        post.RemovePhoto();

        Assert.False(post.HasPhoto);
        Assert.Null(post.PhotoCredit);
        Assert.Equal(3, post.ArtVersion);
    }

    [Fact]
    public void Photo_RequiresEditablePost_AndARef()
    {
        var post = Draft();
        Assert.Equal(SocialErrors.PhotoRequired, post.SetPhoto(" ", null, null).Error);

        post.Discard();
        Assert.Equal(SocialErrors.NotEditable, post.SetPhoto("pexels:1", null, null).Error);
        Assert.Equal(SocialErrors.NotEditable, post.RemovePhoto().Error);
    }

    [Fact]
    public void PhotoQuery_IsTrimmedAndLimited()
    {
        var post = Draft();

        post.SetPhotoQuery("  family picnic park  ");
        Assert.Equal("family picnic park", post.PhotoQuery);
        Assert.Equal(1, post.ArtVersion);

        post.SetPhotoQuery(new string('x', 300));
        Assert.Equal(SocialText.PhotoQueryMax, post.PhotoQuery!.Length);
    }

    [Fact]
    public void EditingOnlyCaption_KeepsArtVersion()
    {
        var post = Draft();

        post.Edit(Content(caption: "Outra legenda"), post.ScheduledFor, All);

        Assert.Equal(1, post.ArtVersion);
    }

    [Fact]
    public void Edit_RemovesAndAddsChannels()
    {
        var post = Draft(channels: [SocialChannel.Facebook]);

        post.Edit(Content(), post.ScheduledFor, [SocialChannel.Instagram, SocialChannel.GoogleBusiness]);

        Assert.Equal([SocialChannel.Instagram, SocialChannel.GoogleBusiness], post.Channels);
    }

    [Fact]
    public void Draft_Expires_WhenTimePasses()
    {
        var post = Draft(Now.AddHours(1));

        Assert.False(post.ExpireIfOverdue(Now));
        Assert.True(post.ExpireIfOverdue(Now.AddHours(2)));
        Assert.Equal(SocialPostStatus.Expired, post.Status);
        Assert.Empty(post.DueTargets(Now.AddHours(2)));
    }

    [Fact]
    public void DueTargets_OnlyAfterApprovalAndSchedule()
    {
        var post = Draft(Now.AddMinutes(30));
        Assert.Empty(post.DueTargets(Now.AddHours(1)));

        post.Approve(null, Now, Brand, All);

        Assert.Empty(post.DueTargets(Now));
        Assert.Equal(3, post.DueTargets(Now.AddHours(1)).Count);
    }

    [Fact]
    public void AllChannelsPublished_PostIsPublished()
    {
        var post = Approved();
        foreach (var ch in All)
        {
            post.StartPublishing(ch, Now);
            post.MarkPublished(ch, "id-" + ch, "https://x/" + ch, Now);
        }

        Assert.Equal(SocialPostStatus.Published, post.Status);
    }

    [Fact]
    public void RetryableFailure_SchedulesNextAttempt_ThenFailsAfterMaxAttempts()
    {
        var post = Approved([SocialChannel.Facebook]);
        var t = Now;
        for (var i = 1; i < SocialPost.MaxAttempts; i++)
        {
            post.StartPublishing(SocialChannel.Facebook, t);
            post.MarkFailed(SocialChannel.Facebook, "fora do ar", retryable: true, t);
            var target = post.Targets.Single();
            Assert.Equal(SocialTargetStatus.Pending, target.Status);
            Assert.True(target.NextAttemptAt > t);
            Assert.Empty(post.DueTargets(t));
            t = target.NextAttemptAt!.Value;
        }

        post.StartPublishing(SocialChannel.Facebook, t);
        post.MarkFailed(SocialChannel.Facebook, "fora do ar", retryable: true, t);

        Assert.Equal(SocialTargetStatus.Failed, post.Targets.Single().Status);
        Assert.Equal(SocialPostStatus.Failed, post.Status);
    }

    [Fact]
    public void OneChannelFails_PostIsPartiallyPublished_AndCanRetry()
    {
        var post = Approved([SocialChannel.Facebook, SocialChannel.Instagram]);
        post.StartPublishing(SocialChannel.Facebook, Now);
        post.MarkPublished(SocialChannel.Facebook, "1", null, Now);
        post.StartPublishing(SocialChannel.Instagram, Now);
        post.MarkFailed(SocialChannel.Instagram, "imagem recusada", retryable: false, Now);

        Assert.Equal(SocialPostStatus.PartiallyPublished, post.Status);

        Assert.True(post.Retry(Now).IsSuccess);
        Assert.Equal(SocialPostStatus.Publishing, post.Status);
        var due = Assert.Single(post.DueTargets(Now));
        Assert.Equal(SocialChannel.Instagram, due.Channel);
    }

    [Fact]
    public void StuckPublishing_IsFailedForManualCheck_NotRepeated()
    {
        var post = Approved([SocialChannel.Instagram]);
        post.StartPublishing(SocialChannel.Instagram, Now);

        Assert.False(post.FailStuckTargets(Now.AddMinutes(5)));
        Assert.True(post.FailStuckTargets(Now.AddMinutes(20)));
        Assert.Equal(SocialPostStatus.Failed, post.Status);
        Assert.Contains("Confira", post.Targets.Single().LastError);
    }

    [Fact]
    public void PublishedPost_CannotBeEdited()
    {
        var post = Approved([SocialChannel.Facebook]);
        post.StartPublishing(SocialChannel.Facebook, Now);
        post.MarkPublished(SocialChannel.Facebook, "1", null, Now);

        Assert.Equal(SocialErrors.NotEditable, post.Edit(Content(), Now, All).Error);
        Assert.Equal(SocialErrors.NotEditable, post.Discard().Error);
    }

    [Fact]
    public void ComplianceWarnings_FlagRiskyTerms()
    {
        var post = SocialPost.Create(Content(caption: "Rendimento garantido de 10% e o melhor seguro!"), Now, All).Value;

        Assert.True(post.ComplianceWarnings.Count >= 3);
    }

    [Fact]
    public void AiNotes_AreKept_AndLintIsRecomputedOnEdit()
    {
        var post = SocialPost.Create(Content(caption: "Seguro garantido"), Now, All, "anthropic/claude", ["Nota da IA"]).Value;
        Assert.Contains("Nota da IA", post.ComplianceWarnings);
        Assert.Contains(post.ComplianceWarnings, w => w.Contains("garantido"));

        post.Edit(Content(caption: "Texto tranquilo"), Now, All);

        Assert.Equal(["Nota da IA"], post.ComplianceWarnings);
    }

    private static SocialPost Approved(SocialChannel[]? channels = null)
    {
        var post = Draft(Now, channels ?? All);
        Assert.True(post.Approve(null, Now, Brand, All).IsSuccess);
        return post;
    }
}

public class SocialTextTests
{
    private static readonly SocialBrand Brand = new("ARG Corretora", "202012345", "#0f6e5c", null, null);

    [Fact]
    public void Caption_AlwaysEndsWithSusepFooter()
    {
        var caption = SocialText.BuildCaption("Olá", ["#vida"], Brand);

        Assert.EndsWith("ARG Corretora · Corretora de seguros · SUSEP nº 202012345", caption);
        Assert.Contains("#vida", caption);
    }

    [Fact]
    public void Caption_WithSite_EndsWithTheSiteLink_InsteadOfTheBio()
    {
        var brand = Brand with { SiteUrl = "https://arg.vitta.app.br" };

        var caption = SocialText.BuildCaption("Fale com a gente pelo link da bio.", ["#vida"], brand);

        Assert.StartsWith("Fale com a gente pelo site.\n\n🌐 arg.vitta.app.br\n\n#vida", caption);
        Assert.DoesNotContain("bio", caption);
        Assert.Contains("Link na bio", SocialText.BuildCaption("Link na bio", [], Brand)); // sem site, fica como esta
    }

    [Fact]
    public void WhatsAppText_HasClickableSite_AndAtMostThreeHashtags_WithoutSusep()
    {
        var brand = Brand with { SiteUrl = "https://arg.vitta.app.br/" };

        var text = SocialText.BuildWhatsAppText("Olá!", ["#a", "#b", "#c", "#d"], brand);

        Assert.Equal("Olá!\n\n🌐 https://arg.vitta.app.br\n\n#a #b #c", text);
    }

    [Fact]
    public void Caption_IsCutToInstagramLimit() =>
        Assert.Equal(SocialText.InstagramCaptionLimit, SocialText.BuildCaption(new string('a', 3000), [], Brand).Length);

    [Fact]
    public void GoogleText_HasFooterAndNoHashtags()
    {
        var text = SocialText.BuildGoogleText("Resumo", Brand);

        Assert.Equal("Resumo\n\nARG Corretora · Corretora de seguros · SUSEP nº 202012345", text);
    }

    [Fact]
    public void Hashtags_AreNormalized() =>
        Assert.Equal(["#seguroDeVida", "#proteção", "#familia"],
            SocialText.NormalizeHashtags(["seguroDeVida, #proteção", "#familia!", "#familia", "#"]));
}

public class SocialPlannerTests
{
    private static SocialSettings Settings(int perWeek = 3, DayOfWeek[]? days = null)
    {
        var s = SocialSettings.CreateDefault();
        var r = s.Update(new SocialSettingsData([], ["vida"], ["Dicas"], perWeek, days ?? [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday],
            new TimeOnly(10, 0), SocialTone.Friendly, [], [SocialChannel.Instagram], false, 14));
        Assert.True(r.IsSuccess);
        return s;
    }

    private static readonly SocialTopic[] Topics =
    [
        new(SocialTopicKind.InsuranceType, "Seguro de vida"),
        new(SocialTopicKind.Insurer, "MAG", Guid.NewGuid()),
        new(SocialTopicKind.General, "Dicas"),
    ];

    // 2026-12-07 e uma segunda-feira.
    private static readonly DateOnly Monday = new(2026, 12, 7);

    [Fact]
    public void Plan_UsesChosenWeekdays()
    {
        var slots = SocialPlanner.Plan(Settings(), Topics, Monday, new TimeOnly(8, 0), 7, [], []);

        Assert.Equal([Monday, Monday.AddDays(2), Monday.AddDays(4)], slots.Select(s => s.Date));
        Assert.All(slots, s => Assert.Equal(new TimeOnly(10, 0), s.Time));
    }

    [Fact]
    public void Plan_SkipsTodayWhenTimePassed() =>
        Assert.DoesNotContain(SocialPlanner.Plan(Settings(), Topics, Monday, new TimeOnly(11, 0), 7, [], []), s => s.Date == Monday);

    [Fact]
    public void Plan_RespectsPostsPerWeek_CountingExistingPosts()
    {
        var slots = SocialPlanner.Plan(Settings(perWeek: 2), Topics, Monday, new TimeOnly(8, 0), 7, [Monday.AddDays(1)], []);

        Assert.Equal([Monday], slots.Select(s => s.Date));
    }

    [Fact]
    public void Plan_AddsSpecialDates_OnAnyWeekday_AndKeepsRegularPostsOffThatDay()
    {
        // 2026-12-21 (segunda) a 2027-01-03: Natal (sexta 25) e Ano Novo (sexta 01) caem em dias de post.
        var start = new DateOnly(2026, 12, 21);
        var specials = SpecialDates.Between(start, start.AddDays(13));
        var slots = SocialPlanner.Plan(Settings(), Topics, start, new TimeOnly(8, 0), 14, [], [], 30, specials);

        var natal = Assert.Single(slots, s => s.Date == new DateOnly(2026, 12, 25));
        Assert.Equal(new SocialTopic(SocialTopicKind.SpecialDate, "Natal"), natal.Topic);
        var anoNovo = Assert.Single(slots, s => s.Date == new DateOnly(2027, 1, 1));
        Assert.Equal(SocialTopicKind.SpecialDate, anoNovo.Topic.Kind);
        Assert.Equal(slots.OrderBy(s => s.Date).Select(s => s.Date), slots.Select(s => s.Date));
    }

    [Fact]
    public void Plan_SpecialDateOnWeekend_EvenWithoutTopics()
    {
        var sunday = new DateOnly(2027, 5, 9); // Dia das Maes 2027
        var slots = SocialPlanner.Plan(Settings(), [], sunday, new TimeOnly(8, 0), 1, [], [], 30, SpecialDates.Between(sunday, sunday));
        Assert.Equal("Dia das Mães", Assert.Single(slots).Topic.Label);
    }

    [Theory]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    public void SpecialDates_Easter(int y, int m, int d) =>
        Assert.Contains(SpecialDates.ForYear(y), s => s.Label == "Páscoa" && s.Date == new DateOnly(y, m, d));

    [Fact]
    public void SpecialDates_MothersAndFathersDay2026() =>
        Assert.Equal([new DateOnly(2026, 5, 10), new DateOnly(2026, 8, 9)],
            SpecialDates.ForYear(2026).Where(s => s.Label is "Dia das Mães" or "Dia dos Pais").Select(s => s.Date));

    [Fact]
    public void Plan_SkipsBusyDays() =>
        Assert.DoesNotContain(SocialPlanner.Plan(Settings(), Topics, Monday, new TimeOnly(8, 0), 7, [Monday], []), s => s.Date == Monday);

    [Fact]
    public void Plan_RotatesTopics_LeastRecentFirst()
    {
        var slots = SocialPlanner.Plan(Settings(), Topics, Monday, new TimeOnly(8, 0), 7, [], ["Seguro de vida", "Dicas"]);

        Assert.Equal(["MAG", "Dicas", "Seguro de vida"], slots.Select(s => s.Topic.Label));
    }

    [Fact]
    public void Settings_RequireATopicAndAWeekday()
    {
        var s = SocialSettings.CreateDefault();
        Assert.Equal(SocialErrors.TopicsRequired, s.Update(new SocialSettingsData([], [], [], 3, [DayOfWeek.Monday], new TimeOnly(10, 0),
            SocialTone.Friendly, [], [SocialChannel.Instagram], false, 14)).Error);
        Assert.Equal(SocialErrors.WeekdaysRequired, s.Update(new SocialSettingsData([], ["vida"], [], 3, [], new TimeOnly(10, 0),
            SocialTone.Friendly, [], [SocialChannel.Instagram], false, 14)).Error);
    }
}
