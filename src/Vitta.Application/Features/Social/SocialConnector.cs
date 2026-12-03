using System.Text.Json;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Common;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

/// <summary>
/// Liga a corretora as redes depois do login: troca o code pelos tokens, lista Paginas/fichas e grava as contas
/// (tokens cifrados). Com mais de uma opcao, guarda a lista (cifrada, 30 min) e o corretor escolhe na tela.
/// </summary>
public sealed class SocialConnector(
    IMetaClient meta, IGoogleBusinessClient google, ISocialAccountRepository accounts, ISecretProtector protector,
    SocialOptions options, TimeProvider time, IUnitOfWork uow)
{
    private sealed record MetaPayload(IReadOnlyList<MetaPage> Pages);
    private sealed record GooglePayload(OAuthTokens Tokens, IReadOnlyList<GoogleLocation> Locations);

    /// <returns>Id do pedido de escolha quando ha varias opcoes; nulo quando ja conectou.</returns>
    public async Task<Result<Guid?>> ConnectAsync(SocialNetwork network, string code, Guid? userId, CancellationToken ct)
    {
        var redirect = options.CallbackUrl(network);
        try
        {
            if (network == SocialNetwork.Meta)
            {
                var userToken = await meta.ExchangeCodeAsync(code, redirect, ct);
                var pages = await meta.ListPagesAsync(userToken.AccessToken, ct);
                if (pages.Count == 0)
                {
                    return SocialConnectErrors.NoPages;
                }

                if (pages.Count == 1)
                {
                    await SaveMetaAsync(pages[0], userId, ct);
                    return (Guid?)null;
                }

                return await SaveRequestAsync(network, JsonSerializer.Serialize(new MetaPayload(pages)), userId, ct);
            }

            var tokens = await google.ExchangeCodeAsync(code, redirect, ct);
            var locations = await google.ListLocationsAsync(tokens.AccessToken, ct);
            if (locations.Count == 0)
            {
                return SocialConnectErrors.NoLocations;
            }

            if (locations.Count == 1)
            {
                await SaveGoogleAsync(tokens, locations[0], userId, ct);
                return (Guid?)null;
            }

            return await SaveRequestAsync(network, JsonSerializer.Serialize(new GooglePayload(tokens, locations)), userId, ct);
        }
        catch (SocialApiException ex)
        {
            return Error.Validation("Social.ConnectFailed", $"Não foi possível conectar: {ex.Message}");
        }
    }

    public async Task<Result<SocialConnectRequestDto>> GetRequestAsync(Guid id, CancellationToken ct)
    {
        if (await LoadAsync(id, ct) is not { } loaded)
        {
            return SocialConnectErrors.RequestNotFound;
        }

        var (request, json) = loaded;
        IReadOnlyList<SocialConnectOptionDto> opts = request.Network == SocialNetwork.Meta
            ? JsonSerializer.Deserialize<MetaPayload>(json)!.Pages
                .Select(p => new SocialConnectOptionDto(p.PageId, p.PageName,
                    p.InstagramUsername is null ? "Sem Instagram profissional ligado" : $"Instagram: @{p.InstagramUsername}")).ToList()
            : JsonSerializer.Deserialize<GooglePayload>(json)!.Locations
                .Select(l => new SocialConnectOptionDto(l.LocationName, l.Title, l.Address)).ToList();
        return new SocialConnectRequestDto(request.Id, request.Network, opts);
    }

    public async Task<Result> ChooseAsync(Guid id, string optionId, CancellationToken ct)
    {
        if (await LoadAsync(id, ct) is not { } loaded)
        {
            return SocialConnectErrors.RequestNotFound;
        }

        var (request, json) = loaded;
        if (request.Network == SocialNetwork.Meta)
        {
            var page = JsonSerializer.Deserialize<MetaPayload>(json)!.Pages.FirstOrDefault(p => p.PageId == optionId);
            if (page is null)
            {
                return SocialConnectErrors.OptionNotFound;
            }

            await SaveMetaAsync(page, request.UserId, ct, save: false);
        }
        else
        {
            var payload = JsonSerializer.Deserialize<GooglePayload>(json)!;
            var location = payload.Locations.FirstOrDefault(l => l.LocationName == optionId);
            if (location is null)
            {
                return SocialConnectErrors.OptionNotFound;
            }

            await SaveGoogleAsync(payload.Tokens, location, request.UserId, ct, save: false);
        }

        accounts.RemoveRequest(request);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<(SocialConnectRequest Request, string Json)?> LoadAsync(Guid id, CancellationToken ct)
    {
        var request = await accounts.GetRequestAsync(id, ct);
        if (request is null || request.IsExpired(time.GetUtcNow()))
        {
            return null;
        }

        try
        {
            return (request, protector.Unprotect(request.PayloadEnc));
        }
        catch (SecretProtectionException)
        {
            return null;
        }
    }

    private async Task<Guid?> SaveRequestAsync(SocialNetwork network, string json, Guid? userId, CancellationToken ct)
    {
        var request = SocialConnectRequest.Create(network, protector.Protect(json), userId, time.GetUtcNow());
        accounts.AddRequest(request);
        await uow.SaveChangesAsync(ct);
        return request.Id;
    }

    /// <summary>Pagina do Facebook + o Instagram profissional ligado a ela (mesmo token da Pagina).</summary>
    private async Task SaveMetaAsync(MetaPage page, Guid? userId, CancellationToken ct, bool save = true)
    {
        var token = protector.Protect(page.PageAccessToken);
        await UpsertAsync(SocialChannel.Facebook, page.PageId, null, page.PageName, token, null, null, userId, ct);
        if (page.InstagramUserId is { } ig)
        {
            await UpsertAsync(SocialChannel.Instagram, ig, page.PageId, "@" + (page.InstagramUsername ?? ig), token, null, null, userId, ct);
        }
        else if (await accounts.GetAsync(SocialChannel.Instagram, ct) is { } old)
        {
            accounts.Remove(old); // a Pagina nova nao tem Instagram: o antigo nao vale mais
        }

        if (save)
        {
            await uow.SaveChangesAsync(ct);
        }
    }

    private async Task SaveGoogleAsync(OAuthTokens tokens, GoogleLocation location, Guid? userId, CancellationToken ct, bool save = true)
    {
        var refresh = tokens.RefreshToken is null ? null : protector.Protect(tokens.RefreshToken);
        await UpsertAsync(SocialChannel.GoogleBusiness, location.LocationName, location.AccountName, location.Title,
            protector.Protect(tokens.AccessToken), refresh, tokens.ExpiresAt, userId, ct);
        if (save)
        {
            await uow.SaveChangesAsync(ct);
        }
    }

    private async Task UpsertAsync(SocialChannel channel, string externalId, string? parent, string name, string tokenEnc, string? refreshEnc,
        DateTimeOffset? expiresAt, Guid? userId, CancellationToken ct)
    {
        if (await accounts.GetAsync(channel, ct) is { } existing)
        {
            existing.Reconnect(externalId, parent, name, tokenEnc, refreshEnc, expiresAt, userId);
        }
        else
        {
            accounts.Add(SocialAccount.Connect(channel, externalId, parent, name, tokenEnc, refreshEnc, expiresAt, userId));
        }
    }
}
