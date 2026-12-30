using System.Text.Encodings.Web;
using Vitta.Application.Features.Social;

namespace Vitta.API.Infrastructure;

/// <summary>
/// Pagina do post aberta pelo link do WhatsApp (#33). Sai pronta do servidor porque o WhatsApp le as etiquetas og: sem
/// executar JavaScript (a pagina Angular nao geraria miniatura).
/// </summary>
internal static class PublicPostPage
{
    public static string Render(PublicPostDto p)
    {
        static string H(string? s) => HtmlEncoder.Default.Encode(s ?? string.Empty);
        var image = $"{p.Url}/arte.jpg?v={p.ArtVersion}.{PublicPostLink.Design}";
        var summary = p.Subtitle ?? (p.Caption.Length > 160 ? p.Caption[..160].TrimEnd() + "…" : p.Caption);
        var site = p.SiteUrl is null ? string.Empty : $"<a class=\"btn\" href=\"{H(p.SiteUrl)}\">Falar com {H(p.BrokerName)}</a>";
        return $$"""
            <!DOCTYPE html>
            <html lang="pt-BR">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <title>{{H(p.Headline)}} · {{H(p.BrokerName)}}</title>
            <meta property="og:type" content="article">
            <meta property="og:locale" content="pt_BR">
            <meta property="og:site_name" content="{{H(p.BrokerName)}}">
            <meta property="og:title" content="{{H(p.Headline)}}">
            <meta property="og:description" content="{{H(summary.ReplaceLineEndings(" "))}}">
            <meta property="og:url" content="{{H(p.Url)}}">
            <meta property="og:image" content="{{H(image)}}">
            <meta property="og:image:type" content="image/jpeg">
            <meta property="og:image:width" content="1200">
            <meta property="og:image:height" content="900">
            <meta name="twitter:card" content="summary_large_image">
            <style>
            body { margin: 0; background: #f2f5f4; color: #16211e; font: 19px/1.55 system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif; }
            main { max-width: 600px; margin: 0 auto; background: #fff; min-height: 100vh; }
            img { display: block; width: 100%; height: auto; }
            .txt { padding: 20px; }
            h1 { font-size: 1.6rem; line-height: 1.25; margin: 0 0 12px; }
            p { white-space: pre-line; margin: 0 0 20px; overflow-wrap: anywhere; }
            .btn { display: block; text-align: center; padding: 14px; border-radius: 10px; background: #16211e; color: #fff; font-weight: 600; text-decoration: none; }
            footer { margin-top: 20px; font-size: .85rem; color: #66756f; }
            </style>
            </head>
            <body>
            <main style="border-top: 6px solid {{H(p.AccentColor)}}">
            <img src="{{H(image)}}" alt="{{H(p.Headline)}}">
            <div class="txt">
            <h1>{{H(p.Headline)}}</h1>
            <p>{{H(p.Caption)}}</p>
            {{site}}
            <footer>{{H(p.Footer)}}</footer>
            </div>
            </main>
            </body>
            </html>
            """;
    }
}
