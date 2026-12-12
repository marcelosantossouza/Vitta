using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Common;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

/// <summary>
/// Foto do banco de imagens na arte do post: a IA sugere a cena, a Vitta escolhe a primeira foto ao gerar e o corretor
/// pode trocar no editor (6 opcoes + busca livre) ou voltar para a arte so com a cor. A foto e baixada e guardada no banco.
/// </summary>
public sealed class SocialPhotoService(IStockPhotoService stock, ISocialPostRepository posts, ILogger<SocialPhotoService> logger)
{
    public const int Options = 6;

    public bool IsEnabled => stock.IsEnabled;

    /// <summary>Busca sem a IA (post feito a mao): o assunto, em portugues.</summary>
    public static (string Query, string? Locale) DefaultQuery(SocialPost post) =>
        post.PhotoQuery is { } q ? (q, null) : (post.TopicLabel, "pt-BR");

    /// <summary>Usa a primeira foto da busca sugerida. Falha do banco de fotos nao impede o post (fica a arte de cor).</summary>
    public async Task TryAutoPickAsync(SocialPost post, CancellationToken ct)
    {
        if (!stock.IsEnabled || post.HasPhoto)
        {
            return;
        }

        try
        {
            var (query, locale) = DefaultQuery(post);
            var first = (await stock.SearchAsync(query, 1, 1, locale, ct)).FirstOrDefault();
            if (first is not null)
            {
                await ApplyAsync(post, first.Ref, ct);
            }
        }
        catch (StockPhotoException ex)
        {
            logger.LogWarning(ex, "Banco de fotos indisponivel ao gerar o post {PostId}", post.Id);
        }
    }

    /// <summary>Baixa a foto e coloca na arte. Lanca <see cref="StockPhotoException"/>.</summary>
    public async Task<Result> ApplyAsync(SocialPost post, string photoRef, CancellationToken ct)
    {
        if (!post.IsEditable)
        {
            return SocialErrors.NotEditable;
        }

        if (await stock.DownloadAsync(photoRef, ct) is not { } file)
        {
            return SocialErrors.PhotoNotFound;
        }

        var result = post.SetPhoto(file.Photo.Ref, file.Photo.Photographer, file.Photo.PageUrl);
        if (result.IsFailure)
        {
            return result;
        }

        if (await posts.GetPhotoAsync(post.Id, ct) is { } existing)
        {
            existing.Replace(file.Photo.Ref, file.Data);
        }
        else
        {
            posts.AddPhoto(SocialPostPhoto.Create(post.Id, file.Photo.Ref, file.Data));
        }

        return Result.Success();
    }

    /// <summary>Bytes da foto atual do post (nulo = sem foto).</summary>
    public async Task<byte[]?> LoadAsync(SocialPost post, CancellationToken ct) =>
        post.HasPhoto && await posts.GetPhotoAsync(post.Id, ct) is { } photo ? photo.Data : null;
}

// ---------- Buscar opcoes ----------

/// <param name="Enabled">Falso = servidor sem chave do banco de fotos.</param>
public sealed record SocialPhotoSearchDto(bool Enabled, string Query, int Page, IReadOnlyList<StockPhoto> Photos);

/// <param name="Query">Vazio = a sugestao da IA para o post (ou o assunto).</param>
public sealed record SearchSocialPhotosQuery(Guid? PostId, string? Query, int Page) : IQuery<Result<SocialPhotoSearchDto>>;

public sealed class SearchSocialPhotosHandler(ISocialPostRepository posts, IStockPhotoService stock)
    : IQueryHandler<SearchSocialPhotosQuery, Result<SocialPhotoSearchDto>>
{
    public async ValueTask<Result<SocialPhotoSearchDto>> Handle(SearchSocialPhotosQuery q, CancellationToken ct)
    {
        var page = Math.Clamp(q.Page, 1, 20);
        string query;
        string? locale = "pt-BR";
        if (q.Query?.Trim() is { Length: > 0 } typed)
        {
            query = typed.Length > SocialText.PhotoQueryMax ? typed[..SocialText.PhotoQueryMax] : typed;
        }
        else if (q.PostId is { } id && await posts.GetByIdAsync(id, ct) is { } post)
        {
            (query, locale) = SocialPhotoService.DefaultQuery(post);
        }
        else
        {
            return SocialErrors.PhotoRequired;
        }

        if (!stock.IsEnabled)
        {
            return new SocialPhotoSearchDto(false, query, page, []);
        }

        try
        {
            return new SocialPhotoSearchDto(true, query, page, await stock.SearchAsync(query, page, SocialPhotoService.Options, locale, ct));
        }
        catch (StockPhotoException ex)
        {
            return SocialErrors.PhotoUnavailable(ex.Message);
        }
    }
}

// ---------- Trocar / tirar ----------

public sealed record SetSocialPostPhotoCommand(Guid Id, string PhotoRef) : ICommand<Result>;

public sealed class SetSocialPostPhotoHandler(ISocialPostRepository posts, SocialPhotoService photos, IUnitOfWork uow)
    : ICommandHandler<SetSocialPostPhotoCommand, Result>
{
    public async ValueTask<Result> Handle(SetSocialPostPhotoCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        if (!photos.IsEnabled)
        {
            return SocialErrors.PhotosDisabled;
        }

        if (string.IsNullOrWhiteSpace(c.PhotoRef))
        {
            return SocialErrors.PhotoRequired;
        }

        Result result;
        try
        {
            result = await photos.ApplyAsync(post, c.PhotoRef.Trim(), ct);
        }
        catch (StockPhotoException ex)
        {
            return SocialErrors.PhotoUnavailable(ex.Message);
        }

        if (result.IsSuccess)
        {
            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}

public sealed record RemoveSocialPostPhotoCommand(Guid Id) : ICommand<Result>;

public sealed class RemoveSocialPostPhotoHandler(ISocialPostRepository posts, IUnitOfWork uow) : ICommandHandler<RemoveSocialPostPhotoCommand, Result>
{
    public async ValueTask<Result> Handle(RemoveSocialPostPhotoCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.Id, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        var result = post.RemovePhoto();
        if (result.IsFailure)
        {
            return result;
        }

        if (await posts.GetPhotoAsync(post.Id, ct) is { } photo)
        {
            posts.RemovePhoto(photo);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
