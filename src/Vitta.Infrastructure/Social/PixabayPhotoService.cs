using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vitta.Application.Abstractions.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// Banco de fotos Pixabay (https://pixabay.com/api/docs/): gratis, uso comercial liberado, sem credito obrigatorio.
/// O Pixabay pede que a imagem seja baixada e guardada (nao usar o link dele direto): a foto escolhida vai para o banco da Vitta.
/// So baixa de *.pixabay.com, a partir do id (nunca de uma URL vinda do navegador).
/// </summary>
internal sealed class PixabayPhotoService(HttpClient http, SocialOptions options) : IStockPhotoService
{
    public const string Prefix = "pixabay:";
    private const long MaxBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string? Key => string.IsNullOrWhiteSpace(options.Photos.PixabayApiKey) ? null : options.Photos.PixabayApiKey.Trim();

    public bool IsEnabled => Key is not null;

    public string? ProviderName => IsEnabled ? "Pixabay" : null;

    public async Task<IReadOnlyList<StockPhoto>> SearchAsync(string query, int page, int perPage, string? locale, CancellationToken ct = default)
    {
        var q = query.Trim();
        if (Key is null || q.Length == 0)
        {
            return [];
        }

        // O Pixabay aceita ate 100 caracteres na busca e de 3 a 200 por pagina.
        var lang = locale?.StartsWith("pt", StringComparison.OrdinalIgnoreCase) == true ? "pt" : "en";
        var url = Url($"q={Uri.EscapeDataString(q.Length > 100 ? q[..100] : q)}&lang={lang}&image_type=photo&safesearch=true"
            + $"&page={Math.Clamp(page, 1, 20)}&per_page={Math.Clamp(perPage, 3, 30)}");
        var result = await GetAsync(url, ct);
        return (result?.Hits ?? []).Select(ToStock).Where(p => p is not null).Select(p => p!).Take(Math.Max(1, perPage)).ToList();
    }

    public async Task<StockPhotoFile?> DownloadAsync(string photoRef, CancellationToken ct = default)
    {
        if (Key is null || !photoRef.StartsWith(Prefix, StringComparison.Ordinal)
            || !long.TryParse(photoRef[Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        var hit = (await GetAsync(Url($"id={id.ToString(CultureInfo.InvariantCulture)}"), ct))?.Hits?.FirstOrDefault();
        var stock = hit is null ? null : ToStock(hit);
        var src = hit?.LargeImageURL ?? hit?.WebformatURL;
        if (stock is null || !IsPixabayImage(src))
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

    private string Url(string query) => $"https://pixabay.com/api/?key={Uri.EscapeDataString(Key!)}&{query}";

    private async Task<SearchResponse?> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            // Id que nao existe mais: o Pixabay responde 400 "[ERROR 400] ..." sem ser chave invalida.
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                if (response.StatusCode == HttpStatusCode.BadRequest && !body.Contains("key", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                throw new StockPhotoException(response.StatusCode switch
                {
                    HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "chave do banco de imagens inválida",
                    HttpStatusCode.TooManyRequests => "limite de buscas do banco de imagens atingido",
                    _ => $"o banco de imagens respondeu {(int)response.StatusCode}",
                });
            }

            return await response.Content.ReadFromJsonAsync<SearchResponse>(Json, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new StockPhotoException("o banco de imagens não respondeu", ex);
        }
    }

    private static StockPhoto? ToStock(PixabayHit h)
    {
        var thumb = h.WebformatURL ?? h.PreviewURL;
        if (h.Id <= 0 || !IsPixabayImage(thumb) || !IsPixabayPage(h.PageURL))
        {
            return null;
        }

        var user = string.IsNullOrWhiteSpace(h.User) ? "Pixabay" : h.User.Trim();
        var userUrl = h.User_id > 0 && !string.IsNullOrWhiteSpace(h.User)
            ? $"https://pixabay.com/users/{Uri.EscapeDataString(h.User.Trim())}-{h.User_id.ToString(CultureInfo.InvariantCulture)}/"
            : null;
        return new StockPhoto($"{Prefix}{h.Id.ToString(CultureInfo.InvariantCulture)}", thumb!, user, userUrl, h.PageURL!,
            string.IsNullOrWhiteSpace(h.Tags) ? null : h.Tags.Trim(), h.ImageWidth, h.ImageHeight);
    }

    internal static bool IsPixabayImage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && (uri.Host.Equals("pixabay.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".pixabay.com", StringComparison.OrdinalIgnoreCase));

    private static bool IsPixabayPage(string? url) => IsPixabayImage(url);

    private sealed record SearchResponse(int TotalHits, IReadOnlyList<PixabayHit>? Hits);

    private sealed record PixabayHit(
        long Id, string? PageURL, string? Tags, string? PreviewURL, string? WebformatURL, string? LargeImageURL,
        int ImageWidth, int ImageHeight, string? User, long User_id);
}

/// <summary>
/// Escolhe o banco de fotos: Pixabay quando tem chave (principal), senao Pexels. Baixar segue o prefixo da foto
/// ("pixabay:" ou "pexels:"), entao posts antigos com foto do Pexels continuam funcionando enquanto houver a chave dele.
/// </summary>
internal sealed class StockPhotoRouter(PixabayPhotoService pixabay, PexelsPhotoService pexels) : IStockPhotoService
{
    private IStockPhotoService? Active => pixabay.IsEnabled ? pixabay : pexels.IsEnabled ? pexels : null;

    public bool IsEnabled => Active is not null;

    public string? ProviderName => Active?.ProviderName;

    public Task<IReadOnlyList<StockPhoto>> SearchAsync(string query, int page, int perPage, string? locale, CancellationToken ct = default) =>
        Active?.SearchAsync(query, page, perPage, locale, ct) ?? Task.FromResult<IReadOnlyList<StockPhoto>>([]);

    public Task<StockPhotoFile?> DownloadAsync(string photoRef, CancellationToken ct = default) =>
        photoRef.StartsWith(PixabayPhotoService.Prefix, StringComparison.Ordinal) ? pixabay.DownloadAsync(photoRef, ct)
        : photoRef.StartsWith(PexelsPhotoService.Prefix, StringComparison.Ordinal) ? pexels.DownloadAsync(photoRef, ct)
        : Task.FromResult<StockPhotoFile?>(null);
}
