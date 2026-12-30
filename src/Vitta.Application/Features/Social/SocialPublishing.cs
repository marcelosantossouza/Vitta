using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Application.Common;
using Vitta.Domain.Common;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

/// <param name="Published">Redes publicadas nesta rodada.</param>
/// <param name="Failed">Redes que falharam (com ou sem nova tentativa agendada).</param>
public sealed record SocialPublishSummary(int Published, int Failed, int Expired);

/// <summary>
/// Rodada do agendador para a corretora atual: expira rascunhos vencidos, marca publicacoes interrompidas e publica
/// o que esta aprovado e na hora. Cada rede e marcada "publicando" e salva ANTES da chamada externa, para que uma
/// queda no meio nunca gere post duplicado.
/// </summary>
public sealed record PublishDueSocialPostsCommand : ICommand<SocialPublishSummary>;

public sealed class PublishDueSocialPostsHandler(
    ISocialPostRepository posts, ISocialAccountRepository accounts, IMetaClient meta, IGoogleBusinessClient google,
    ISecretProtector protector, SocialArtService art, SocialBrandService brands, TimeProvider time, IUnitOfWork uow,
    ILogger<PublishDueSocialPostsHandler> logger) : ICommandHandler<PublishDueSocialPostsCommand, SocialPublishSummary>
{
    public async ValueTask<SocialPublishSummary> Handle(PublishDueSocialPostsCommand c, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var expired = 0;
        var changed = false;
        foreach (var post in await posts.ListOverdueAsync(now, ct))
        {
            if (post.ExpireIfOverdue(now))
            {
                expired++;
                changed = true;
            }

            changed |= post.FailStuckTargets(now);
        }

        if (changed)
        {
            await uow.SaveChangesAsync(ct);
        }

        var due = await posts.ListDueAsync(now, ct);
        if (due.Count == 0)
        {
            return new SocialPublishSummary(0, 0, expired);
        }

        var accountsByChannel = (await accounts.ListAsync(ct)).ToDictionary(a => a.Channel);
        SocialBrandInfo? brand = null;
        int published = 0, failed = 0;
        foreach (var post in due)
        {
            foreach (var target in post.DueTargets(now))
            {
                brand ??= await brands.GetAsync(ct);
                var ok = await PublishAsync(post, target.Channel, accountsByChannel.GetValueOrDefault(target.Channel), brand, ct);
                if (ok)
                {
                    published++;
                }
                else
                {
                    failed++;
                }
            }
        }

        return new SocialPublishSummary(published, failed, expired);
    }

    private async Task<bool> PublishAsync(SocialPost post, SocialChannel channel, SocialAccount? account, SocialBrandInfo brand, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        if (account is null || !account.IsActive)
        {
            post.StartPublishing(channel, now);
            post.MarkFailed(channel, account is null
                ? $"{channel.Label()} não está conectado. Conecte em Configurações → Redes sociais e clique em Tentar de novo."
                : $"{channel.Label()} precisa ser reconectado: {account.LastError}", retryable: false, now);
            await uow.SaveChangesAsync(ct);
            return false;
        }

        // A arte precisa existir para a URL publica. Ate sair na primeira rede, usa sempre o desenho atual (#37).
        var variant = SocialArtService.VariantFor(channel);
        if (!SocialArtService.IsFrozen(post) || await posts.GetImageAsync(post.Id, variant, ct) is not { } image || image.ArtVersion != post.ArtVersion)
        {
            await art.StoreAsync(post, brand, ct);
        }

        post.StartPublishing(channel, now);
        await uow.SaveChangesAsync(ct); // marca "publicando" antes de chamar a rede

        try
        {
            var imageUrl = art.PublicUrl(post.Id, variant, post.ArtVersion);
            var result = channel switch
            {
                SocialChannel.Facebook => await meta.PublishFacebookPhotoAsync(account.ExternalId, Token(account),
                    imageUrl, SocialText.BuildCaption(post.Caption, post.Hashtags, brand.Brand), ct),
                SocialChannel.Instagram => await PublishInstagramAsync(post, account, imageUrl, brand, ct),
                SocialChannel.GoogleBusiness => await google.CreateLocalPostAsync(await GoogleTokenAsync(account, ct), account.ParentExternalId ?? string.Empty,
                    account.ExternalId, SocialText.BuildGoogleText(post.GoogleSummary ?? post.Caption, brand.Brand), imageUrl, brand.ContactUrl, ct),
                _ => throw new SocialApiException("Rede desconhecida."),
            };
            post.MarkPublished(channel, result.ExternalId, result.Permalink, time.GetUtcNow());
            await uow.SaveChangesAsync(ct);
            logger.LogInformation("Post {PostId} publicado no {Channel}.", post.Id, channel);
            return true;
        }
        catch (Exception ex) when (ex is SocialApiException or SecretProtectionException)
        {
            var api = ex as SocialApiException;
            if (api?.AuthExpired == true || ex is SecretProtectionException)
            {
                account.MarkNeedsReconnect(ex.Message);
            }

            post.MarkFailed(channel, ex.Message, retryable: api?.Retryable == true, time.GetUtcNow());
            await uow.SaveChangesAsync(ct);
            logger.LogWarning("Post {PostId} nao publicado no {Channel}: {Error}", post.Id, channel, ex.Message);
            return false;
        }
    }

    /// <summary>Instagram em 2 passos; o container fica salvo para a nova tentativa nao criar outro.</summary>
    private async Task<PublishedPost> PublishInstagramAsync(SocialPost post, SocialAccount account, string imageUrl, SocialBrandInfo brand, CancellationToken ct)
    {
        var token = Token(account);
        var container = post.Targets.First(t => t.Channel == SocialChannel.Instagram).ContainerId;
        if (container is null)
        {
            container = await meta.CreateInstagramContainerAsync(account.ExternalId, token, imageUrl,
                SocialText.BuildCaption(post.Caption, post.Hashtags, brand.Brand), ct);
            post.SaveInstagramContainer(container);
            await uow.SaveChangesAsync(ct);
        }

        return await meta.PublishInstagramContainerAsync(account.ExternalId, token, container, ct);
    }

    private string Token(SocialAccount account) => protector.Unprotect(account.AccessTokenEnc);

    /// <summary>Token do Google vale ~1 h: renova com o refresh token quando esta para vencer.</summary>
    private async Task<string> GoogleTokenAsync(SocialAccount account, CancellationToken ct)
    {
        if (account.TokenExpiresAt is { } exp && exp > time.GetUtcNow().AddMinutes(2))
        {
            return Token(account);
        }

        if (account.RefreshTokenEnc is null)
        {
            throw new SocialApiException("A conexão com o Google expirou. Conecte de novo.", authExpired: true);
        }

        var tokens = await google.RefreshAsync(protector.Unprotect(account.RefreshTokenEnc), ct);
        account.UpdateAccessToken(protector.Protect(tokens.AccessToken), tokens.ExpiresAt);
        await uow.SaveChangesAsync(ct);
        return tokens.AccessToken;
    }
}

// ---------- Geracao automatica ----------

/// <summary>Uma vez por dia (se ligada): completa o calendario com rascunhos ate N dias a frente. Nada sai sem aprovacao.</summary>
public sealed record AutoGenerateSocialPostsCommand : ICommand<Result<int>>;

public sealed class AutoGenerateSocialPostsHandler(
    ISocialSettingsRepository settings, SocialGenerator generator, Platform.ModuleGate modules, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<AutoGenerateSocialPostsCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(AutoGenerateSocialPostsCommand c, CancellationToken ct)
    {
        var s = await settings.GetAsync(ct);
        var today = time.Today();
        if (s is null || !s.IsAutoGenerateDue(today) || !await modules.HasAsync(Domain.Tenants.TenantModule.SocialAi, ct))
        {
            return 0;
        }

        var result = await generator.GenerateAsync(today, s.AutoGenerateDays, ct);
        if (result.IsFailure)
        {
            return result.Error;
        }

        s.MarkAutoGenerated(today);
        await uow.SaveChangesAsync(ct);
        return result.Value.Count;
    }
}
