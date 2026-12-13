using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vitta.Application.Abstractions.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// Banco de fotos Pexels (https://www.pexels.com/api/): gratis, uso comercial liberado, credito ao fotografo e boa pratica.
/// A foto escolhida e baixada (tamanho "large2x", ~1880px) e guardada no banco da Vitta: a arte nao depende do link externo.
/// So baixa de *.pexels.com, a partir do id (nunca de uma URL vinda do navegador).
/// </summary>
internal sealed class PexelsPhotoService(HttpClient http, SocialOptions options) : IStockPhotoService
{
    public const string Prefix = "pexels:";
    private const long MaxBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string? Key => string.IsNullOrWhiteSpace(options.Photos.PexelsApiKey) ? null : options.Photos.PexelsApiKey.Trim();

    public bool IsEnabled => Key is not null;

    public string? ProviderName => IsEnabled ? "Pexels" : null;

    public async Task<IReadOnlyList<StockPhoto>> SearchAsync(string query, int page, int perPage, string? locale, CancellationToken ct = default)
    {
        var q = query.Trim();
        if (Key is null || q.Length == 0)
        {
            return [];
        }

        var url = $"https://api.pexels.com/v1/search?query={Uri.EscapeDataString(q)}&page={Math.Clamp(page, 1, 20)}"
            + $"&per_page={Math.Clamp(perPage, 1, 30)}" + (locale is null ? string.Empty : $"&locale={Uri.EscapeDataString(locale)}");
        var result = await GetAsync<SearchResponse>(url, ct);
        return (result?.Photos ?? []).Select(ToStock).Where(p => p is not null).Select(p => p!).ToList();
    }

    public async Task<StockPhotoFile?> DownloadAsync(string photoRef, CancellationToken ct = default)
    {
        if (Key is null || !photoRef.StartsWith(Prefix, StringComparison.Ordinal)
            || !long.TryParse(photoRef[Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        var photo = await GetAsync<PexelsPhoto>($"https://api.pexels.com/v1/photos/{id}", ct);
        var stock = photo is null ? null : ToStock(photo);
        var src = photo?.Src?.Large2x ?? photo?.Src?.Large;
        if (stock is null || !IsPexelsImage(src))
        {
            return null;
        }

        try
        {
            using var response = await http.GetAsync(src, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new StockPhotoException($"o banco de imagens respondeu {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength > MaxBytes)
            {
                throw new StockPhotoException("foto grande demais");
            }

            var data = await response.Content.ReadAsByteArrayAsync(ct);
            return data.Length is 0 or > (int)MaxBytes ? throw new StockPhotoException("foto inválida") : new StockPhotoFile(stock, data);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new StockPhotoException("o banco de imagens não respondeu", ex);
        }
    }

    private async Task<T?> GetAsync<T>(string url, CancellationToken ct) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Authorization", Key);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new StockPhotoException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "chave do banco de imagens inválida",
                    HttpStatusCode.TooManyRequests => "limite de buscas do banco de imagens atingido",
                    _ => $"o banco de imagens respondeu {(int)response.StatusCode}",
                });
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new StockPhotoException("o banco de imagens não respondeu", ex);
        }
    }

    private static StockPhoto? ToStock(PexelsPhoto p)
    {
        var thumb = p.Src?.Medium ?? p.Src?.Small;
        if (p.Id <= 0 || !IsPexelsImage(thumb) || string.IsNullOrWhiteSpace(p.Url))
        {
            return null;
        }

        return new StockPhoto($"{Prefix}{p.Id.ToString(CultureInfo.InvariantCulture)}", thumb!, string.IsNullOrWhiteSpace(p.Photographer) ? "Pexels" : p.Photographer.Trim(),
            p.PhotographerUrl, p.Url, string.IsNullOrWhiteSpace(p.Alt) ? null : p.Alt.Trim(), p.Width, p.Height);
    }

    internal static bool IsPexelsImage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && (uri.Host == "images.pexels.com" || uri.Host.EndsWith(".pexels.com", StringComparison.OrdinalIgnoreCase));

    private sealed record SearchResponse(IReadOnlyList<PexelsPhoto>? Photos);

    private sealed record PexelsPhoto(
        long Id, int Width, int Height, string? Url, string? Photographer,
        [property: JsonPropertyName("photographer_url")] string? PhotographerUrl, string? Alt, PexelsSrc? Src);

    private sealed record PexelsSrc(string? Large2x, string? Large, string? Medium, string? Small);
}
