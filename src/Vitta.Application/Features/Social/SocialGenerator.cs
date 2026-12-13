using System.Globalization;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Common;
using Vitta.Application.Features.Settings;
using Vitta.Domain.Common;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

/// <summary>Monta o calendario (dias + assuntos) e pede os textos a IA. Usado pelo botao "Gerar posts" e pela geracao automatica.</summary>
public sealed class SocialGenerator(
    ISocialSettingsRepository settingsRepo,
    ISocialPostRepository posts,
    IInsurerRepository insurers,
    Platform.AiChoiceResolver aiChoice,
    Platform.ModuleGate modules,
    IAiService ai,
    SocialBrandService brands,
    SocialPhotoService photos,
    TimeProvider time)
{
    public const int MaxDays = 60;
    public const int MaxPerRun = 14;

    public static readonly Error SettingsRequired = Error.Validation("Social.SettingsRequired",
        "Defina antes os assuntos e a frequência em Configurações → Redes sociais.");

    public static Error AiUnavailable(string detail) => Error.Validation("Social.AiUnavailable",
        $"A IA não conseguiu escrever os posts agora ({detail}). Tente de novo em instantes ou crie o post à mão.");

    /// <param name="from">Primeiro dia (Brasilia); nulo = hoje.</param>
    public async Task<Result<IReadOnlyList<SocialPost>>> GenerateAsync(DateOnly? from, int days, CancellationToken ct)
    {
        if (await modules.EnsureAsync(Domain.Tenants.TenantModule.SocialAi, ct) is { IsFailure: true } gate)
        {
            return gate.Error;
        }

        var settings = await settingsRepo.GetAsync(ct);
        if (settings is null)
        {
            return SettingsRequired;
        }

        var today = time.Today();
        var start = from is { } f && f > today ? f : today;
        days = Math.Clamp(days, 1, MaxDays);

        var topics = await TopicsAsync(settings, ct);
        if (topics.Count == 0)
        {
            return SocialErrors.TopicsRequired;
        }

        var busy = (await posts.ScheduledDatesAsync(AppClock.BrazilToUtc(start.AddDays(-7), TimeOnly.MinValue), ct))
            .Select(d => DateOnly.FromDateTime(AppClock.ToBrazil(d))).ToHashSet();
        var recent = await posts.RecentTopicsAsync(30, ct);
        var nowTime = start == today ? TimeOnly.FromDateTime(time.LocalNow()) : TimeOnly.MinValue;
        var slots = SocialPlanner.Plan(settings, topics, start, nowTime, days, busy, recent, MaxPerRun,
            await PendingSpecialDatesAsync(start, start.AddDays(days - 1), ct));
        if (slots.Count == 0)
        {
            return Result.Success<IReadOnlyList<SocialPost>>([]);
        }

        var brand = await brands.GetAsync(ct);
        var request = new SocialPostsRequest(
            ToAiBrand(brand), settings.Tone.ToString(), settings.Hashtags,
            slots.Select(s => new SocialAiSlot(s.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), s.Topic.Kind.ToString(), s.Topic.Label)).ToList(),
            await RecentHeadlinesAsync(ct), await aiChoice.ResolveAsync(ct));

        SocialPostsResult result;
        try
        {
            result = await ai.GenerateSocialPostsAsync(request, ct);
        }
        catch (AiUnavailableException ex)
        {
            return AiUnavailable(ex.Message);
        }

        var created = new List<SocialPost>();
        foreach (var (slot, text) in slots.Zip(result.Posts))
        {
            var content = new SocialPostContent(slot.Topic.Kind, slot.Topic.Label, slot.Topic.InsurerId, text.Headline, text.Subtitle,
                text.Caption, text.GoogleSummary, text.Hashtags);
            var post = SocialPost.Create(content, AppClock.BrazilToUtc(slot.Date, slot.Time), settings.DefaultChannels, result.Model, text.ComplianceNotes);
            if (post.IsSuccess)
            {
                post.Value.SetPhotoQuery(text.PhotoQuery);
                posts.Add(post.Value);
                created.Add(post.Value);
            }
        }

        if (settings.UsePhotos)
        {
            foreach (var post in created)
            {
                await photos.TryAutoPickAsync(post, ct);
            }
        }

        return created;
    }

    /// <summary>Datas comemorativas do periodo que ainda nao tem post (nao descartado) com esse assunto.</summary>
    private async Task<IReadOnlyList<SpecialDate>> PendingSpecialDatesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var specials = SpecialDates.Between(from, to);
        if (specials.Count == 0)
        {
            return specials;
        }

        var existing = (await posts.ListAsync(AppClock.BrazilToUtc(from.AddDays(-3), TimeOnly.MinValue), AppClock.BrazilToUtc(to.AddDays(4), TimeOnly.MinValue), ct))
            .Where(p => p.Status != SocialPostStatus.Discarded)
            .Select(p => p.TopicLabel)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return specials.Where(s => !existing.Contains(s.Label)).ToList();
    }

    internal static SocialAiBrand ToAiBrand(SocialBrandInfo info) => new(info.Brand.Name, info.Brand.Susep, info.ContactUrl ?? info.Brand.SiteUrl, null);

    private async Task<IReadOnlyList<string>> RecentHeadlinesAsync(CancellationToken ct)
    {
        var to = time.GetUtcNow().AddDays(60);
        var list = await posts.ListAsync(to.AddDays(-120), to, ct);
        return list.Where(p => p.Status != SocialPostStatus.Discarded).OrderByDescending(p => p.ScheduledFor).Select(p => p.Headline).Take(20).ToList();
    }

    /// <summary>Assuntos escolhidos: seguradoras (nome do catalogo), tipos de seguro e assuntos livres.</summary>
    public async Task<IReadOnlyList<SocialTopic>> TopicsAsync(SocialSettings settings, CancellationToken ct)
    {
        var catalog = (await insurers.ListActiveAsync(ct)).ToDictionary(i => i.Id);
        var list = new List<SocialTopic>();
        list.AddRange(settings.InsuranceTypes.Select(t => SocialSettings.InsuranceTypeLabel(t))
            .Where(l => l is not null).Select(l => new SocialTopic(SocialTopicKind.InsuranceType, l!)));
        list.AddRange(settings.InsurerIds.Where(catalog.ContainsKey)
            .Select(id => new SocialTopic(SocialTopicKind.Insurer, catalog[id].Name, id)));
        list.AddRange(settings.GeneralTopics.Select(g => new SocialTopic(SocialTopicKind.General, g)));
        return list;
    }
}
