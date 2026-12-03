using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Vitta.Application.Abstractions.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// Google Business Profile: OAuth (escopo business.manage, offline para ter refresh token), listagem das fichas
/// (Account Management + Business Information) e publicacao de novidades (localPosts, API v4).
/// </summary>
internal sealed class GoogleBusinessClient(HttpClient http, SocialOptions options) : IGoogleBusinessClient
{
    public const string Scope = "https://www.googleapis.com/auth/business.manage";

    public string AuthorizeUrl(string state, string redirectUri) =>
        "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&access_type=offline&prompt=consent&include_granted_scopes=true" +
        $"&client_id={E(options.Google.ClientId)}&redirect_uri={E(redirectUri)}&scope={E(Scope)}&state={E(state)}";

    public Task<OAuthTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct) =>
        TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri,
            ["client_id"] = options.Google.ClientId ?? "", ["client_secret"] = options.Google.ClientSecret ?? "",
        }, ct);

    public Task<OAuthTokens> RefreshAsync(string refreshToken, CancellationToken ct) =>
        TokenAsync(new()
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken,
            ["client_id"] = options.Google.ClientId ?? "", ["client_secret"] = options.Google.ClientSecret ?? "",
        }, ct);

    public async Task<IReadOnlyList<GoogleLocation>> ListLocationsAsync(string accessToken, CancellationToken ct)
    {
        var accounts = await SendAsync(HttpMethod.Get, "https://mybusinessaccountmanagement.googleapis.com/v1/accounts", accessToken, null, ct);
        var result = new List<GoogleLocation>();
        if (!accounts.TryGetProperty("accounts", out var list))
        {
            return result;
        }

        foreach (var account in list.EnumerateArray())
        {
            var accountName = account.GetProperty("name").GetString()!;
            var locations = await SendAsync(HttpMethod.Get,
                $"https://mybusinessbusinessinformation.googleapis.com/v1/{accountName}/locations?readMask=name,title,storefrontAddress&pageSize=100",
                accessToken, null, ct);
            if (!locations.TryGetProperty("locations", out var locs))
            {
                continue;
            }

            foreach (var l in locs.EnumerateArray())
            {
                result.Add(new GoogleLocation(accountName, l.GetProperty("name").GetString()!,
                    l.TryGetProperty("title", out var t) ? t.GetString() ?? "Ficha" : "Ficha", Address(l)));
            }
        }

        return result;
    }

    public async Task<PublishedPost> CreateLocalPostAsync(string accessToken, string accountName, string locationName, string summary,
        string imageUrl, string? actionUrl, CancellationToken ct)
    {
        var body = new Dictionary<string, object>
        {
            ["languageCode"] = "pt-BR",
            ["summary"] = summary,
            ["topicType"] = "STANDARD",
            ["media"] = new[] { new Dictionary<string, string> { ["mediaFormat"] = "PHOTO", ["sourceUrl"] = imageUrl } },
        };
        if (!string.IsNullOrWhiteSpace(actionUrl))
        {
            body["callToAction"] = new Dictionary<string, string> { ["actionType"] = "LEARN_MORE", ["url"] = actionUrl };
        }

        // localPosts fica em accounts/{a}/locations/{l}; a ficha vem como "locations/{l}".
        var json = await SendAsync(HttpMethod.Post, $"https://mybusiness.googleapis.com/v4/{accountName}/{locationName}/localPosts", accessToken,
            JsonContent.Create(body), ct);
        return new PublishedPost(json.TryGetProperty("name", out var n) ? n.GetString() : null,
            json.TryGetProperty("searchUrl", out var u) ? u.GetString() : null);
    }

    private async Task<OAuthTokens> TokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        var json = await SendAsync(HttpMethod.Post, "https://oauth2.googleapis.com/token", null, new FormUrlEncodedContent(form), ct);
        var expires = json.TryGetProperty("expires_in", out var e) && e.TryGetInt64(out var s) ? DateTimeOffset.UtcNow.AddSeconds(s) : (DateTimeOffset?)null;
        return new OAuthTokens(json.GetProperty("access_token").GetString()!,
            json.TryGetProperty("refresh_token", out var r) ? r.GetString() : null, expires);
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, string? token, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new SocialApiException("Sem conexão com o Google. Nova tentativa em alguns minutos.", retryable: true, inner: ex);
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
                throw new SocialApiException($"Resposta inesperada do Google ({(int)response.StatusCode}).", retryable: (int)response.StatusCode >= 500);
            }

            return response.IsSuccessStatusCode ? json : throw ToException(response.StatusCode, json);
        }
    }

    internal static SocialApiException ToException(HttpStatusCode status, JsonElement json)
    {
        string? message = null;
        string? oauthError = null;
        if (json.TryGetProperty("error", out var e))
        {
            if (e.ValueKind == JsonValueKind.String)
            {
                oauthError = e.GetString(); // erros do endpoint de token: {"error":"invalid_grant","error_description":...}
                message = json.TryGetProperty("error_description", out var d) ? d.GetString() : oauthError;
            }
            else if (e.TryGetProperty("message", out var m))
            {
                message = m.GetString();
            }
        }

        var text = $"Google: {message ?? "erro desconhecido"} ({(int)status})";
        if (status == HttpStatusCode.Unauthorized || oauthError is "invalid_grant" or "unauthorized_client")
        {
            return new SocialApiException("A conexão com o Google Meu Negócio expirou ou foi removida. Conecte de novo. " + text, authExpired: true);
        }

        if (status == HttpStatusCode.Forbidden)
        {
            return new SocialApiException(text + ". Confira se a conta é proprietária/administradora da ficha e se o acesso à API do Business Profile foi aprovado.");
        }

        return new SocialApiException(text, retryable: status == HttpStatusCode.TooManyRequests || (int)status >= 500);
    }

    private static string? Address(JsonElement location)
    {
        if (!location.TryGetProperty("storefrontAddress", out var a))
        {
            return null;
        }

        var lines = a.TryGetProperty("addressLines", out var l) ? string.Join(", ", l.EnumerateArray().Select(x => x.GetString())) : "";
        var city = a.TryGetProperty("locality", out var c) ? c.GetString() : null;
        return string.Join(" · ", new[] { lines, city }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static string E(string? value) => Uri.EscapeDataString(value ?? string.Empty);
}
