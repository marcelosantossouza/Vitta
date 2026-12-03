using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Vitta.Application.Abstractions.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// Graph API da Meta (Facebook + Instagram). Uma Pagina do Facebook publica fotos; o Instagram profissional ligado a
/// ela publica em 2 passos (container + media_publish). Toda chamada leva appsecret_proof (recomendado pela Meta).
/// </summary>
internal sealed class MetaGraphClient(HttpClient http, SocialOptions options) : IMetaClient
{
    public static readonly string[] Scopes =
    [
        "pages_show_list", "pages_read_engagement", "pages_manage_posts", "instagram_basic", "instagram_content_publish", "business_management",
    ];

    private string Version => options.Meta.GraphVersion;
    private string Graph => $"https://graph.facebook.com/{Version}";

    public string AuthorizeUrl(string state, string redirectUri) =>
        $"https://www.facebook.com/{Version}/dialog/oauth?client_id={E(options.Meta.AppId)}&redirect_uri={E(redirectUri)}" +
        $"&state={E(state)}&response_type=code&scope={E(string.Join(',', Scopes))}";

    public async Task<OAuthTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct)
    {
        var shortLived = await GetAsync($"{Graph}/oauth/access_token?client_id={E(options.Meta.AppId)}&client_secret={E(options.Meta.AppSecret)}" +
            $"&redirect_uri={E(redirectUri)}&code={E(code)}", token: null, ct);
        var shortToken = shortLived.GetProperty("access_token").GetString()!;

        // Token longo (~60 dias). Tokens de Pagina obtidos com ele nao expiram.
        var longLived = await GetAsync($"{Graph}/oauth/access_token?grant_type=fb_exchange_token&client_id={E(options.Meta.AppId)}" +
            $"&client_secret={E(options.Meta.AppSecret)}&fb_exchange_token={E(shortToken)}", token: null, ct);
        var expires = longLived.TryGetProperty("expires_in", out var e) && e.TryGetInt64(out var secs) ? DateTimeOffset.UtcNow.AddSeconds(secs) : (DateTimeOffset?)null;
        return new OAuthTokens(longLived.GetProperty("access_token").GetString()!, null, expires);
    }

    public async Task<IReadOnlyList<MetaPage>> ListPagesAsync(string userAccessToken, CancellationToken ct)
    {
        var json = await GetAsync($"{Graph}/me/accounts?fields=id,name,access_token,instagram_business_account%7Bid,username%7D&limit=100", userAccessToken, ct);
        var pages = new List<MetaPage>();
        foreach (var p in json.GetProperty("data").EnumerateArray())
        {
            string? igId = null, igUser = null;
            if (p.TryGetProperty("instagram_business_account", out var ig))
            {
                igId = ig.GetProperty("id").GetString();
                igUser = ig.TryGetProperty("username", out var u) ? u.GetString() : null;
            }

            pages.Add(new MetaPage(p.GetProperty("id").GetString()!, p.GetProperty("name").GetString()!, p.GetProperty("access_token").GetString()!, igId, igUser));
        }

        return pages;
    }

    public async Task<PublishedPost> PublishFacebookPhotoAsync(string pageId, string pageToken, string imageUrl, string message, CancellationToken ct)
    {
        var json = await PostAsync($"{Graph}/{pageId}/photos", pageToken, new() { ["url"] = imageUrl, ["message"] = message }, ct);
        var postId = json.TryGetProperty("post_id", out var pid) ? pid.GetString() : json.GetProperty("id").GetString();
        return new PublishedPost(postId, postId is null ? null : $"https://www.facebook.com/{postId}");
    }

    public async Task<string> CreateInstagramContainerAsync(string igUserId, string token, string imageUrl, string caption, CancellationToken ct)
    {
        var json = await PostAsync($"{Graph}/{igUserId}/media", token, new() { ["image_url"] = imageUrl, ["caption"] = caption }, ct);
        return json.GetProperty("id").GetString()!;
    }

    public async Task<PublishedPost> PublishInstagramContainerAsync(string igUserId, string token, string containerId, CancellationToken ct)
    {
        var json = await PostAsync($"{Graph}/{igUserId}/media_publish", token, new() { ["creation_id"] = containerId }, ct);
        var mediaId = json.GetProperty("id").GetString()!;
        string? permalink = null;
        try
        {
            permalink = (await GetAsync($"{Graph}/{mediaId}?fields=permalink", token, ct)).GetProperty("permalink").GetString();
        }
        catch (SocialApiException)
        {
            // Ja publicou; o link e so conveniencia.
        }

        return new PublishedPost(mediaId, permalink);
    }

    private Task<JsonElement> GetAsync(string url, string? token, CancellationToken ct) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, WithToken(url, token)), ct);

    private Task<JsonElement> PostAsync(string url, string token, Dictionary<string, string> form, CancellationToken ct)
    {
        form["access_token"] = token;
        form["appsecret_proof"] = Proof(token);
        return SendAsync(new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) }, ct);
    }

    private string WithToken(string url, string? token) =>
        token is null ? url : $"{url}{(url.Contains('?') ? '&' : '?')}access_token={E(token)}&appsecret_proof={Proof(token)}";

    private string Proof(string token) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Meta.AppSecret ?? string.Empty), Encoding.UTF8.GetBytes(token)));

    private async Task<JsonElement> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new SocialApiException("Sem conexão com a Meta. Nova tentativa em alguns minutos.", retryable: true, inner: ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            JsonElement json;
            try
            {
                json = JsonDocument.Parse(body.Length == 0 ? "{}" : body).RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new SocialApiException($"Resposta inesperada da Meta ({(int)response.StatusCode}).", retryable: (int)response.StatusCode >= 500);
            }

            if (response.IsSuccessStatusCode && !json.TryGetProperty("error", out _))
            {
                return json;
            }

            throw ToException(response.StatusCode, json);
        }
    }

    /// <summary>Codigos da Graph API: 190 = token invalido; 4/17/32/613 = limite; 9007 = midia ainda processando.</summary>
    internal static SocialApiException ToException(HttpStatusCode status, JsonElement json)
    {
        var error = json.TryGetProperty("error", out var e) ? e : default;
        var message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("error_user_msg", out var um) ? um.GetString()
            : error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var m) ? m.GetString() : null;
        var code = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci) ? ci : 0;
        var sub = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("error_subcode", out var s) && s.TryGetInt32(out var si) ? si : 0;
        var transient = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("is_transient", out var t) && t.ValueKind == JsonValueKind.True;

        var text = $"Meta: {message ?? "erro desconhecido"} (código {code.ToString(CultureInfo.InvariantCulture)}{(sub > 0 ? "/" + sub : "")})";
        if (code == 190 || status == HttpStatusCode.Unauthorized)
        {
            return new SocialApiException("A conexão com o Facebook/Instagram expirou ou foi removida. Conecte de novo. " + text, authExpired: true);
        }

        var retryable = transient || code is 1 or 2 or 4 or 17 or 32 or 341 or 613 or 9007 || sub == 2207027 || (int)status >= 500;
        return new SocialApiException(text, retryable);
    }

    private static string E(string? value) => Uri.EscapeDataString(value ?? string.Empty);
}
