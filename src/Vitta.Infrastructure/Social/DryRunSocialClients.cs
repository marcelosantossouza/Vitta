using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Social;

namespace Vitta.Infrastructure.Social;

// Modo simulado (Social:DryRun=true): o fluxo inteiro funciona sem Meta/Google. O "login" volta direto para o
// callback e a publicacao so registra no log. Usado em desenvolvimento e nos testes.
// Para testar a tela de escolha, o code "dryrun-multi" devolve duas Paginas/fichas.

internal sealed class DryRunMetaClient(ILogger<DryRunMetaClient> logger) : IMetaClient
{
    public string AuthorizeUrl(string state, string redirectUri) => $"{redirectUri}?code=dryrun&state={Uri.EscapeDataString(state)}";

    public Task<OAuthTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct) =>
        Task.FromResult(new OAuthTokens($"dryrun-user-token:{code}", null, DateTimeOffset.UtcNow.AddDays(60)));

    public Task<IReadOnlyList<MetaPage>> ListPagesAsync(string userAccessToken, CancellationToken ct)
    {
        IReadOnlyList<MetaPage> pages = userAccessToken.EndsWith("multi", StringComparison.Ordinal)
            ? [new("1001", "Página Simulada", "dryrun-page-1001", "17841001", "corretora.simulada"), new("1002", "Outra Página", "dryrun-page-1002", null, null)]
            : [new("1001", "Página Simulada", "dryrun-page-1001", "17841001", "corretora.simulada")];
        return Task.FromResult(pages);
    }

    public Task<PublishedPost> PublishFacebookPhotoAsync(string pageId, string pageToken, string imageUrl, string message, CancellationToken ct)
    {
        logger.LogInformation("[simulado] Facebook {PageId}: {ImageUrl}\n{Message}", pageId, imageUrl, message);
        var id = $"{pageId}_{Random.Shared.Next(100000, 999999)}";
        return Task.FromResult(new PublishedPost(id, null));
    }

    public Task<string> CreateInstagramContainerAsync(string igUserId, string token, string imageUrl, string caption, CancellationToken ct)
    {
        logger.LogInformation("[simulado] Instagram {IgUserId} container: {ImageUrl}", igUserId, imageUrl);
        return Task.FromResult($"container-{Guid.NewGuid():N}");
    }

    public Task<PublishedPost> PublishInstagramContainerAsync(string igUserId, string token, string containerId, CancellationToken ct)
    {
        logger.LogInformation("[simulado] Instagram {IgUserId} publish {Container}", igUserId, containerId);
        return Task.FromResult(new PublishedPost($"ig-{Random.Shared.Next(100000, 999999)}", null));
    }
}

internal sealed class DryRunGoogleClient(ILogger<DryRunGoogleClient> logger) : IGoogleBusinessClient
{
    public string AuthorizeUrl(string state, string redirectUri) => $"{redirectUri}?code=dryrun&state={Uri.EscapeDataString(state)}";

    public Task<OAuthTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct) =>
        Task.FromResult(new OAuthTokens($"dryrun-google-token:{code}", "dryrun-refresh", DateTimeOffset.UtcNow.AddHours(1)));

    public Task<OAuthTokens> RefreshAsync(string refreshToken, CancellationToken ct) =>
        Task.FromResult(new OAuthTokens("dryrun-google-token:refreshed", null, DateTimeOffset.UtcNow.AddHours(1)));

    public Task<IReadOnlyList<GoogleLocation>> ListLocationsAsync(string accessToken, CancellationToken ct)
    {
        IReadOnlyList<GoogleLocation> list = accessToken.EndsWith("multi", StringComparison.Ordinal)
            ? [new("accounts/1", "locations/11", "Corretora Simulada", "Rua Exemplo, 100 · Rio de Janeiro"), new("accounts/1", "locations/12", "Filial Simulada", null)]
            : [new("accounts/1", "locations/11", "Corretora Simulada", "Rua Exemplo, 100 · Rio de Janeiro")];
        return Task.FromResult(list);
    }

    public Task<PublishedPost> CreateLocalPostAsync(string accessToken, string accountName, string locationName, string summary, string imageUrl,
        string? actionUrl, CancellationToken ct)
    {
        logger.LogInformation("[simulado] Google {Location}: {ImageUrl} ({Action})\n{Summary}", locationName, imageUrl, actionUrl, summary);
        return Task.FromResult(new PublishedPost($"{accountName}/{locationName}/localPosts/{Random.Shared.Next(1000, 9999)}", null));
    }
}
