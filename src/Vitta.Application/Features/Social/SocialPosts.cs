using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Features.Settings;
using Vitta.Domain.Common;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

public sealed record SocialTargetDto(
    SocialChannel Channel, SocialTargetStatus Status, int Attempts, DateTimeOffset? NextAttemptAt, DateTimeOffset? PublishedAt,
    string? Permalink, string? LastError);

/// <param name="FinalCaption">Legenda como sai no Instagram/Facebook (com hashtags e rodape SUSEP).</param>
/// <param name="FinalGoogleText">Texto como sai no Google (com rodape).</param>
public sealed record SocialPostDto(
    Guid Id, DateTimeOffset ScheduledFor, SocialPostStatus Status, SocialTopicKind TopicKind, string TopicLabel, Guid? InsurerId,
    string Headline, string? Subtitle, string Caption, string? GoogleSummary, IReadOnlyList<string> Hashtags,
    IReadOnlyList<string> ComplianceWarnings, string? GeneratedBy, DateTimeOffset? ApprovedAt, int ArtVersion,
    IReadOnlyList<SocialTargetDto> Targets, string FinalCaption, string FinalGoogleText,
    bool HasPhoto, string? PhotoQuery, string? PhotoCredit, string? PhotoPageUrl, string WhatsAppText, bool CanReopen);

internal static class SocialPostMapping
{
    public static SocialPostDto ToDto(this SocialPost p, SocialBrand brand) => new(
        p.Id, p.ScheduledFor, p.Status, p.TopicKind, p.TopicLabel, p.InsurerId, p.Headline, p.Subtitle, p.Caption, p.GoogleSummary,
        p.Hashtags, p.ComplianceWarnings, p.GeneratedBy, p.ApprovedAt, p.ArtVersion,
        p.Targets.OrderBy(t => t.Channel)
            .Select(t => new SocialTargetDto(t.Channel, t.Status, t.Attempts, t.NextAttemptAt, t.PublishedAt, t.Permalink, t.LastError)).ToList(),
        SocialText.BuildCaption(p.Caption, p.Hashtags, brand),
        SocialText.BuildGoogleText(p.GoogleSummary ?? p.Caption, brand),
        p.HasPhoto, p.PhotoQuery, p.PhotoCredit, p.PhotoPageUrl,
        SocialText.BuildWhatsAppText(p.Caption, p.Hashtags, brand), p.CanReopen);
}

// ---------- Listar / detalhar ----------

/// <param name="From">Inicio (UTC, inclusivo).</param>
/// <param name="To">Fim (UTC, exclusivo). Maximo de 100 dias.</param>
public sealed record GetSocialPostsQuery(DateTimeOffset From, DateTimeOffset To) : IQuery<IReadOnlyList<SocialPostDto>>;

public sealed class GetSocialPostsHandler(ISocialPostRepository posts, SocialBrandService brands) : IQueryHandler<GetSocialPostsQuery, IReadOnlyList<SocialPostDto>>
{
    public async ValueTask<IReadOnlyList<SocialPostDto>> Handle(GetSocialPostsQuery q, CancellationToken ct)
    {
        var to = q.To > q.From.AddDays(100) ? q.From.AddDays(100) : q.To;
        var brand = (await brands.GetAsync(ct)).Brand;
        return (await posts.ListAsync(q.From, to, ct)).Select(p => p.ToDto(brand)).ToList();
    }
}

public sealed record GetSocialPostQuery(Guid Id) : IQuery<Result<SocialPostDto>>;

public sealed class GetSocialPostHandler(ISocialPostRepository posts, SocialBrandService brands) : IQueryHandler<GetSocialPostQuery, Result<SocialPostDto>>
{
    public async ValueTask<Result<SocialPostDto>> Handle(GetSocialPostQuery q, CancellationToken ct) =>
        await posts.GetByIdAsync(q.Id, ct) is { } post ? post.ToDto((await brands.GetAsync(ct)).Brand) : SocialErrors.PostNotFound;
}

// ---------- Gerar com IA ----------

public sealed record GenerateSocialPostsCommand(DateOnly? From, int Days) : ICommand<Result<IReadOnlyList<Guid>>>;

public sealed class GenerateSocialPostsHandler(SocialGenerator generator, IUnitOfWork uow) : ICommandHandler<GenerateSocialPostsCommand, Result<IReadOnlyList<Guid>>>
{
    public async ValueTask<Result<IReadOnlyList<Guid>>> Handle(GenerateSocialPostsCommand c, CancellationToken ct)
    {
        var result = await generator.GenerateAsync(c.From, c.Days <= 0 ? 14 : c.Days, ct);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await uow.SaveChangesAsync(ct);
        return result.Value.Select(p => p.Id).ToList();
    }
}

// ---------- Criar / editar a mao ----------

public sealed record SocialPostInput(
    DateTimeOffset ScheduledFor, SocialTopicKind TopicKind, string TopicLabel, Guid? InsurerId, string Headline, string? Subtitle,
    string Caption, string? GoogleSummary, IReadOnlyList<string>? Hashtags, IReadOnlyList<SocialChannel> Channels)
{
    public SocialPostContent ToContent() => new(TopicKind, TopicLabel, InsurerId, Headline, Subtitle, Caption, GoogleSummary, Hashtags);
}

public sealed record CreateSocialPostCommand(SocialPostInput Input) : ICommand<Result<Guid>>;

internal sealed class CreateSocialPostValidator : AbstractValidator<CreateSocialPostCommand>
{
    public CreateSocialPostValidator() => RuleFor(x => x.Input).NotNull();
}

public sealed class CreateSocialPostHandler(ISocialPostRepository posts, IUnitOfWork uow) : ICommandHandler<CreateSocialPostCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateSocialPostCommand c, CancellationToken ct)
    {
        var created = SocialPost.Create(c.Input.ToContent(), c.Input.ScheduledFor, c.Input.Channels ?? []);
        if (created.IsFailure)
        {
            return created.Error;
        }

        posts.Add(created.Value);
        await uow.SaveChangesAsync(ct);
        return created.Value.Id;
    }
}

public sealed record UpdateSocialPostCommand(Guid Id, SocialPostInput Input) : ICommand<Result>;

public sealed class UpdateSocialPostHandler(ISocialPostRepository posts, IUnitOfWork uow) : ICommandHandler<UpdateSocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateSocialPostCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        var result = post.Edit(c.Input.ToContent(), c.Input.ScheduledFor, c.Input.Channels ?? []);
        if (result.IsSuccess)
        {
            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}

// ---------- Refazer com IA ----------

public sealed record RewriteSocialPostCommand(Guid Id, string? Instruction) : ICommand<Result>;

public sealed class RewriteSocialPostHandler(
    ISocialPostRepository posts, ISocialSettingsRepository settings, Platform.AiChoiceResolver aiChoice, Platform.ModuleGate modules, IAiService ai,
    SocialBrandService brands, IUnitOfWork uow) : ICommandHandler<RewriteSocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(RewriteSocialPostCommand c, CancellationToken ct)
    {
        if (await modules.EnsureAsync(Domain.Tenants.TenantModule.SocialAi, ct) is { IsFailure: true } gate)
        {
            return gate;
        }

        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        if (!post.IsEditable)
        {
            return SocialErrors.NotEditable;
        }

        var s = await settings.GetAsync(ct) ?? SocialSettings.CreateDefault();
        var instruction = c.Instruction?.Trim() is { Length: > 0 } i ? (i.Length > 500 ? i[..500] : i) : null;
        var request = new SocialRewriteRequest(
            SocialGenerator.ToAiBrand(await brands.GetAsync(ct)), s.Tone.ToString(), s.Hashtags,
            new SocialAiCurrentPost(post.TopicKind.ToString(), post.TopicLabel, post.Headline, post.Subtitle, post.Caption, post.GoogleSummary),
            instruction, await aiChoice.ResolveAsync(ct));

        SocialRewriteResult rewritten;
        try
        {
            rewritten = await ai.RewriteSocialPostAsync(request, ct);
        }
        catch (AiUnavailableException ex)
        {
            return SocialGenerator.AiUnavailable(ex.Message);
        }

        var p = rewritten.Post;
        var result = post.Rewrite(p.Headline, p.Subtitle, p.Caption, p.GoogleSummary, p.Hashtags, rewritten.Model, p.ComplianceNotes);
        if (result.IsSuccess)
        {
            if (p.PhotoQuery is not null)
            {
                post.SetPhotoQuery(p.PhotoQuery); // a foto fica; a busca sugerida acompanha o texto novo
            }

            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}

// ---------- Aprovar / desaprovar / descartar / tentar de novo ----------

public sealed record ApproveSocialPostCommand(Guid Id) : ICommand<Result>;

public sealed class ApproveSocialPostHandler(
    ISocialPostRepository posts, ISocialAccountRepository accounts, SocialBrandService brands, SocialArtService art,
    ICurrentUser user, TimeProvider time, IUnitOfWork uow) : ICommandHandler<ApproveSocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(ApproveSocialPostCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        var connected = (await accounts.ListAsync(ct)).Where(a => a.IsActive).Select(a => a.Channel).ToList();
        var brand = await brands.GetAsync(ct);
        var result = post.Approve(user.UserId, time.GetUtcNow(), brand.Brand, connected);
        if (result.IsFailure)
        {
            return result;
        }

        // A arte que vai para as redes e gravada agora, com a marca atual (logo/cor/SUSEP).
        await art.StoreAsync(post, brand, ct);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record UnapproveSocialPostCommand(Guid Id) : ICommand<Result>;

public sealed class UnapproveSocialPostHandler(ISocialPostRepository posts, IUnitOfWork uow) : ICommandHandler<UnapproveSocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(UnapproveSocialPostCommand c, CancellationToken ct) =>
        await SocialPostActions.RunAsync(posts, uow, c.Id, p => p.Unapprove(), ct);
}

public sealed record ReopenSocialPostCommand(Guid Id) : ICommand<Result>;

public sealed class ReopenSocialPostHandler(ISocialPostRepository posts, ISocialDeliveryRepository deliveries, IUnitOfWork uow)
    : ICommandHandler<ReopenSocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(ReopenSocialPostCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        var result = post.Reopen();
        if (result.IsSuccess)
        {
            await deliveries.ClearAsync(post.Id, ct); // a fila de clientes tambem recomeca
            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}

/// <summary>Novo rascunho com o mesmo texto e a mesma foto (para um post ja publicado ou para reaproveitar).</summary>
public sealed record DuplicateSocialPostCommand(Guid Id) : ICommand<Result<Guid>>;

public sealed class DuplicateSocialPostHandler(ISocialPostRepository posts, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<DuplicateSocialPostCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(DuplicateSocialPostCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        // Mesma data se ainda nao passou; senao, daqui a 1 hora (o corretor ajusta no editor).
        var now = time.GetUtcNow();
        var when = post.ScheduledFor > now.AddMinutes(30) ? post.ScheduledFor : now.AddHours(1);
        var copy = post.Duplicate(when);
        if (copy.IsFailure)
        {
            return copy.Error;
        }

        if (post.HasPhoto && await posts.GetPhotoAsync(post.Id, ct) is { } photo
            && copy.Value.SetPhoto(photo.PhotoRef, post.PhotoCredit, post.PhotoPageUrl).IsSuccess)
        {
            posts.AddPhoto(SocialPostPhoto.Create(copy.Value.Id, photo.PhotoRef, photo.Data));
        }

        posts.Add(copy.Value);
        await uow.SaveChangesAsync(ct);
        return copy.Value.Id;
    }
}

public sealed record DiscardSocialPostCommand(Guid Id) : ICommand<Result>;

public sealed class DiscardSocialPostHandler(ISocialPostRepository posts, IUnitOfWork uow) : ICommandHandler<DiscardSocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(DiscardSocialPostCommand c, CancellationToken ct) =>
        await SocialPostActions.RunAsync(posts, uow, c.Id, p => p.Discard(), ct);
}

public sealed record RetrySocialPostCommand(Guid Id) : ICommand<Result>;

public sealed class RetrySocialPostHandler(ISocialPostRepository posts, TimeProvider time, IUnitOfWork uow) : ICommandHandler<RetrySocialPostCommand, Result>
{
    public async ValueTask<Result> Handle(RetrySocialPostCommand c, CancellationToken ct) =>
        await SocialPostActions.RunAsync(posts, uow, c.Id, p => p.Retry(time.GetUtcNow()), ct);
}

internal static class SocialPostActions
{
    public static async Task<Result> RunAsync(ISocialPostRepository posts, IUnitOfWork uow, Guid id, Func<SocialPost, Result> action, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        var result = action(post);
        if (result.IsSuccess)
        {
            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}

// ---------- Arte ----------

/// <summary>Arte do post para o editor: gravada (se aprovado e atual) ou montada na hora com a marca atual.</summary>
public sealed record GetSocialPostArtQuery(Guid Id, PostArtVariant Variant) : IQuery<byte[]?>;

public sealed class GetSocialPostArtHandler(ISocialPostRepository posts, SocialBrandService brands, SocialArtService art)
    : IQueryHandler<GetSocialPostArtQuery, byte[]?>
{
    public async ValueTask<byte[]?> Handle(GetSocialPostArtQuery q, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(q.Id, ct) is not { } post)
        {
            return null;
        }

        if (post.Status != SocialPostStatus.Draft && post.Status != SocialPostStatus.Expired
            && await posts.GetImageAsync(post.Id, q.Variant, ct) is { } stored && stored.ArtVersion == post.ArtVersion)
        {
            return stored.Data;
        }

        return await art.RenderAsync(post, await brands.GetAsync(ct), q.Variant, ct);
    }
}

/// <summary>Previa enquanto o corretor digita (nada e salvo).</summary>
/// <param name="PostId">Post sendo editado: a previa usa a foto dele.</param>
public sealed record PreviewSocialArtQuery(string Headline, string? Subtitle, string? TopicLabel, PostArtVariant Variant, Guid? PostId = null)
    : IQuery<byte[]>;

public sealed class PreviewSocialArtHandler(ISocialPostRepository posts, SocialPhotoService photos, SocialBrandService brands, SocialArtService art)
    : IQueryHandler<PreviewSocialArtQuery, byte[]>
{
    public async ValueTask<byte[]> Handle(PreviewSocialArtQuery q, CancellationToken ct)
    {
        var headline = SocialTextLimits.Cut(q.Headline, SocialText.HeadlineMax) ?? "Título do post";
        var photo = q.PostId is { } id && await posts.GetByIdAsync(id, ct) is { } post ? await photos.LoadAsync(post, ct) : null;
        return art.Render(headline, SocialTextLimits.Cut(q.Subtitle, SocialText.SubtitleMax), SocialTextLimits.Cut(q.TopicLabel, 120),
            await brands.GetAsync(ct), q.Variant, photo);
    }
}

/// <summary>Arte para a URL publica (Meta/Google): so com assinatura valida e post aprovado.</summary>
public sealed record GetPublicSocialMediaQuery(Guid PostId, PostArtVariant Variant, int ArtVersion, string? Token) : IQuery<byte[]?>;

public sealed class GetPublicSocialMediaHandler(ISocialPostRepository posts, SocialArtService art) : IQueryHandler<GetPublicSocialMediaQuery, byte[]?>
{
    public async ValueTask<byte[]?> Handle(GetPublicSocialMediaQuery q, CancellationToken ct)
    {
        if (!art.VerifyPublic(q.PostId, q.Variant, q.ArtVersion, q.Token))
        {
            return null;
        }

        var image = await posts.GetPublicImageAsync(q.PostId, q.Variant, ct);
        return image is not null && image.ArtVersion == q.ArtVersion ? image.Data : null;
    }
}

internal static class SocialTextLimits
{
    public static string? Cut(string? value, int max)
    {
        var t = value?.Trim().ReplaceLineEndings(" ");
        return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
    }
}
