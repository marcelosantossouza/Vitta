using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

/// <summary>Arte dos posts: previa ao vivo (editor), arte fixa gravada na aprovacao e URL publica que a Meta/Google baixam.</summary>
public sealed class SocialArtService(
    IPostArtRenderer renderer, ISocialPostRepository posts, SocialPhotoService photos, ISecretProtector protector, SocialOptions options)
{
    public static IReadOnlyList<PostArtVariant> VariantsFor(IEnumerable<SocialChannel> channels)
    {
        var list = channels.ToList();
        var variants = new List<PostArtVariant>();
        if (list.Any(c => c is SocialChannel.Facebook or SocialChannel.Instagram or SocialChannel.WhatsApp))
        {
            variants.Add(PostArtVariant.Feed);
        }

        if (list.Contains(SocialChannel.GoogleBusiness))
        {
            variants.Add(PostArtVariant.Google);
        }

        return variants;
    }

    /// <summary>Ja publicado em alguma rede: a arte gravada e a que esta la. No WhatsApp nada fica publicado.</summary>
    public static bool IsFrozen(SocialPost post) =>
        post.Targets.Any(t => t.Channel != SocialChannel.WhatsApp && t.Status == SocialTargetStatus.Published);

    public static PostArtVariant VariantFor(SocialChannel channel) =>
        channel == SocialChannel.GoogleBusiness ? PostArtVariant.Google : PostArtVariant.Feed;

    public byte[] Render(string headline, string? subtitle, string? topic, SocialBrandInfo brand, PostArtVariant variant, byte[]? photo = null) =>
        renderer.Render(new PostArtSpec(headline, subtitle, topic, brand.Brand, brand.Logo, photo), variant);

    /// <summary>Arte do post com os textos e a foto salvos.</summary>
    public async Task<byte[]> RenderAsync(SocialPost post, SocialBrandInfo brand, PostArtVariant variant, CancellationToken ct) =>
        Render(post.Headline, post.Subtitle, post.TopicLabel, brand, variant, await photos.LoadAsync(post, ct));

    /// <summary>Grava a arte de cada variante usada pelo post (na aprovacao, com a marca atual).</summary>
    public async Task StoreAsync(SocialPost post, SocialBrandInfo brand, CancellationToken ct)
    {
        var photo = await photos.LoadAsync(post, ct);
        foreach (var variant in VariantsFor(post.Channels))
        {
            var png = Render(post.Headline, post.Subtitle, post.TopicLabel, brand, variant, photo);
            var existing = await posts.GetImageAsync(post.Id, variant, ct);
            if (existing is null)
            {
                posts.AddImage(SocialPostImage.Create(post.Id, variant, post.ArtVersion, png));
            }
            else
            {
                existing.Replace(post.ArtVersion, png);
            }
        }
    }

    /// <summary>URL publica e assinada da arte (nao da para adivinhar; so serve post aprovado).</summary>
    public string PublicUrl(Guid postId, PostArtVariant variant, int artVersion)
    {
        var baseUrl = (options.PublicBaseUrl ?? string.Empty).TrimEnd('/');
        var v = variant.ToString().ToLowerInvariant();
        return $"{baseUrl}/api/public/social/media/{postId}/{v}.png?v={artVersion}&t={protector.Sign(SignedData(postId, variant, artVersion))}";
    }

    public bool VerifyPublic(Guid postId, PostArtVariant variant, int artVersion, string? token) =>
        token is not null && protector.Verify(SignedData(postId, variant, artVersion), token);

    private static string SignedData(Guid postId, PostArtVariant variant, int artVersion) => $"social-media:{postId:N}:{variant}:{artVersion}";
}
