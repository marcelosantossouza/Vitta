using System.Globalization;
using SkiaSharp;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// Arte do post com a marca da corretora: fundo na cor principal, logo, assunto, titulo grande, subtitulo e rodape com
/// nome + SUSEP. Fontes Poppins (OFL) embutidas: o container da API nao tem fontes instaladas.
/// O texto fica branco ou escuro conforme o contraste com a cor escolhida.
/// Com foto: a foto cobre o fundo, uma camada na cor da marca (mais escura embaixo) garante a leitura e o texto fica
/// branco, na parte de baixo, deixando a foto aparecer em cima.
/// </summary>
internal sealed class PostArtRenderer : IPostArtRenderer
{
    private static readonly Lazy<SKTypeface> Bold = new(() => LoadFont("Poppins-Bold.ttf"));
    private static readonly Lazy<SKTypeface> Medium = new(() => LoadFont("Poppins-Medium.ttf"));
    private static readonly Lazy<SKTypeface> Regular = new(() => LoadFont("Poppins-Regular.ttf"));

    private sealed record Layout(int Width, int Height, float Margin, float HeadlineMax, float HeadlineMin, int HeadlineLines, float Subtitle, float Footer);

    private static readonly Layout Feed = new(1080, 1350, 90, 100, 54, 5, 44, 170);
    private static readonly Layout Google = new(1200, 900, 80, 84, 46, 4, 38, 140);

    public byte[] Render(PostArtSpec spec, PostArtVariant variant)
    {
        var l = variant == PostArtVariant.Google ? Google : Feed;
        var accent = ParseColor(spec.Brand.AccentColor);
        using var photo = spec.Photo is { Length: > 0 } photoBytes ? SKImage.FromEncodedData(photoBytes) : null;
        var light = photo is null && Luminance(accent) > 0.55; // fundo claro -> texto escuro
        var ink = light ? new SKColor(0x1f, 0x29, 0x37) : SKColors.White;

        var info = new SKImageInfo(l.Width, l.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;

        if (photo is null)
        {
            DrawBackground(c, l, accent);
        }
        else
        {
            DrawPhoto(c, l, photo, accent, l.Height - l.Footer);
        }

        // Topo: logo (num cartao branco, para qualquer logo aparecer bem) ou o nome da corretora.
        var y = l.Margin;
        var logoBottom = DrawLogo(c, spec, l, y, ink);
        y = logoBottom + l.Margin * 0.6f;

        // Assunto como etiqueta.
        if (!string.IsNullOrWhiteSpace(spec.TopicLabel))
        {
            y = DrawTag(c, spec.TopicLabel!.ToUpper(new CultureInfo("pt-BR")), l, y, ink) + l.Margin * 0.45f;
        }

        // Titulo: a maior fonte que couber nas linhas e na altura disponiveis.
        var footerTop = l.Height - l.Footer;
        var maxWidth = l.Width - 2 * l.Margin;
        var subtitleHeight = string.IsNullOrWhiteSpace(spec.Subtitle) ? 0 : l.Subtitle * 1.35f * 3 + l.Margin * 0.4f;
        var available = footerTop - l.Margin * 0.8f - y - subtitleHeight;
        var (size, lines) = FitHeadline(spec.Headline, maxWidth, available, l);
        using var subtitleFont = new SKFont(Medium.Value, l.Subtitle);
        var subtitleLines = string.IsNullOrWhiteSpace(spec.Subtitle) ? [] : Wrap(spec.Subtitle!, subtitleFont, maxWidth).Take(3).ToList();

        // Centraliza titulo + subtitulo no espaco entre a etiqueta e o rodape (um pouco acima do centro).
        var lineHeight = size * 1.12f;
        var block = lines.Count * lineHeight + (subtitleLines.Count == 0 ? 0 : l.Margin * 0.4f + subtitleLines.Count * l.Subtitle * 1.35f);
        var free = footerTop - l.Margin * 0.8f - y - block;
        if (free > 0)
        {
            y += free * (photo is null ? 0.4f : 1f); // com foto, o texto desce e a foto aparece em cima
        }

        using (var font = new SKFont(Bold.Value, size))
        using (var paint = new SKPaint { Color = ink, IsAntialias = true })
        {
            foreach (var line in lines)
            {
                y += lineHeight;
                c.DrawText(line, l.Margin, y - size * 0.22f, SKTextAlign.Left, font, paint);
            }
        }

        if (subtitleLines.Count > 0)
        {
            y += l.Margin * 0.4f;
            using var paint = new SKPaint { Color = ink.WithAlpha(220), IsAntialias = true };
            foreach (var line in subtitleLines)
            {
                y += l.Subtitle * 1.35f;
                c.DrawText(line, l.Margin, y - l.Subtitle * 0.3f, SKTextAlign.Left, subtitleFont, paint);
            }
        }

        DrawFooter(c, spec.Brand, l, footerTop);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public byte[] ToJpeg(byte[] png, int maxWidth)
    {
        using var source = SKImage.FromEncodedData(png);
        var scale = Math.Min(1f, (float)maxWidth / source.Width);
        var info = new SKImageInfo((int)Math.Round(source.Width * scale), (int)Math.Round(source.Height * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.DrawImage(source, new SKRect(0, 0, info.Width, info.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 82);
        return data.ToArray();
    }

    private static void DrawBackground(SKCanvas c, Layout l, SKColor accent)
    {
        var darker = Shade(accent, 0.72f);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(l.Width, l.Height), [accent, darker], SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, l.Width, l.Height, paint);

        // Circulos decorativos discretos.
        using var deco = new SKPaint { Color = SKColors.White.WithAlpha(18), IsAntialias = true };
        c.DrawCircle(l.Width * 0.92f, l.Height * 0.08f, l.Width * 0.32f, deco);
        c.DrawCircle(l.Width * 0.05f, l.Height * 0.78f, l.Width * 0.16f, deco);
    }

    /// <summary>Foto cobrindo o fundo (corte central) + camada na cor da marca, escurecendo para baixo onde fica o texto.</summary>
    private static void DrawPhoto(SKCanvas c, Layout l, SKImage photo, SKColor accent, float footerTop)
    {
        var scale = Math.Max((float)l.Width / photo.Width, (float)l.Height / photo.Height);
        var w = photo.Width * scale;
        var h = photo.Height * scale;
        var dest = new SKRect((l.Width - w) / 2, (l.Height - h) / 2, (l.Width + w) / 2, (l.Height + h) / 2);
        using (var paint = new SKPaint { IsAntialias = true })
        {
            c.DrawImage(photo, dest, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        }

        // Cor da marca por cima de tudo (leve) e um degrade escuro na metade de baixo, para o texto branco.
        using (var tint = new SKPaint { Color = accent.WithAlpha(56) })
        {
            c.DrawRect(0, 0, l.Width, l.Height, tint);
        }

        // Cor clara (amarelo, branco) escurecida fica "suja": usa um quase preto neutro.
        var dark = Luminance(accent) > 0.4 ? new SKColor(0x11, 0x18, 0x27) : Shade(accent, 0.3f);
        using var fade = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(0, footerTop),
                [dark.WithAlpha(100), dark.WithAlpha(0), dark.WithAlpha(150), dark.WithAlpha(215), dark.WithAlpha(240)],
                [0f, 0.25f, 0.45f, 0.7f, 1f], SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, l.Width, footerTop, fade);
    }

    /// <summary>Devolve onde o bloco do topo termina (y).</summary>
    private static float DrawLogo(SKCanvas c, PostArtSpec spec, Layout l, float top, SKColor ink)
    {
        using var decoded = spec.Logo is { Length: > 0 } bytes ? SKBitmap.Decode(bytes) : null;
        if (decoded is not null && decoded.Width > 0 && decoded.Height > 0)
        {
            // Logo enviado com margem (branca, transparente ou um quadro de outra cor) ficava pequenino: corta as
            // bordas lisas e usa a cor delas no cartao, para o logo ocupar o cartao inteiro.
            var (area, background) = LogoContent(decoded);
            using var logo = SKImage.FromBitmap(decoded);
            var maxW = l.Width * 0.46f;
            var maxH = l.Height * 0.13f;
            var scale = Math.Min(maxW / area.Width, maxH / area.Height);
            var w = area.Width * scale;
            var h = area.Height * scale;
            var pad = Math.Max(14f, Math.Min(w, h) * 0.12f);
            using var card = new SKPaint { Color = background ?? SKColors.White, IsAntialias = true };
            c.DrawRoundRect(new SKRect(l.Margin, top, l.Margin + w + 2 * pad, top + h + 2 * pad), pad, pad, card);
            using var paint = new SKPaint { IsAntialias = true };
            c.DrawImage(logo, area, new SKRect(l.Margin + pad, top + pad, l.Margin + pad + w, top + pad + h),
                new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
            return top + h + 2 * pad;
        }

        var size = l.Subtitle * 0.95f;
        using var font = new SKFont(Bold.Value, size);
        using var text = new SKPaint { Color = ink, IsAntialias = true };
        c.DrawText(Ellipsize(spec.Brand.Name, font, l.Width - 2 * l.Margin), l.Margin, top + size, SKTextAlign.Left, font, text);
        return top + size * 1.2f;
    }

    /// <summary>
    /// Parte do logo com conteudo, sem as bordas de cor lisa (ate 3 camadas: margem branca, quadro cinza...), e a cor
    /// opaca da ultima borda cortada (nulo = transparente ou sem borda: cartao branco).
    /// </summary>
    internal static (SKRect Area, SKColor? Background) LogoContent(SKBitmap bmp)
    {
        var area = new SKRectI(0, 0, bmp.Width, bmp.Height);
        SKColor? background = null;
        for (var layer = 0; layer < 3; layer++)
        {
            var corner = bmp.GetPixel(area.Left, area.Top);
            if (!SameColor(corner, bmp.GetPixel(area.Right - 1, area.Top)) || !SameColor(corner, bmp.GetPixel(area.Left, area.Bottom - 1))
                || !SameColor(corner, bmp.GetPixel(area.Right - 1, area.Bottom - 1)))
            {
                break;
            }

            var inner = Trim(bmp, area, corner);
            if (inner.Width < 8 || inner.Height < 8 || inner == area)
            {
                break;
            }

            area = inner;
            background = corner.Alpha < 200 ? background : corner.WithAlpha(255);
        }

        // Um respiro pequeno em volta do conteudo.
        var margin = (int)(Math.Min(area.Width, area.Height) * 0.03f);
        area = new SKRectI(Math.Max(0, area.Left - margin), Math.Max(0, area.Top - margin),
            Math.Min(bmp.Width, area.Right + margin), Math.Min(bmp.Height, area.Bottom + margin));
        return (new SKRect(area.Left, area.Top, area.Right, area.Bottom), background);
    }

    private static SKRectI Trim(SKBitmap bmp, SKRectI area, SKColor bg)
    {
        bool RowIsBg(int y)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                if (!SameColor(bmp.GetPixel(x, y), bg)) return false;
            }

            return true;
        }

        bool ColIsBg(int x, int y0, int y1)
        {
            for (var y = y0; y < y1; y++)
            {
                if (!SameColor(bmp.GetPixel(x, y), bg)) return false;
            }

            return true;
        }

        int top = area.Top, bottom = area.Bottom;
        while (top < bottom && RowIsBg(top)) top++;
        while (bottom > top && RowIsBg(bottom - 1)) bottom--;
        int left = area.Left, right = area.Right;
        while (left < right && ColIsBg(left, top, bottom)) left++;
        while (right > left && ColIsBg(right - 1, top, bottom)) right--;
        return new SKRectI(left, top, right, bottom);
    }

    /// <summary>Mesma cor, com folga para compressao JPEG; transparentes contam como iguais entre si.</summary>
    private static bool SameColor(SKColor a, SKColor b)
    {
        if (a.Alpha < 24 && b.Alpha < 24)
        {
            return true;
        }

        return Math.Abs(a.Alpha - b.Alpha) <= 24 && Math.Abs(a.Red - b.Red) <= 18 && Math.Abs(a.Green - b.Green) <= 18 && Math.Abs(a.Blue - b.Blue) <= 18;
    }

    private static float DrawTag(SKCanvas c, string label, Layout l, float top, SKColor ink)
    {
        var size = l.Subtitle * 0.62f;
        using var font = new SKFont(Medium.Value, size);
        var text = Ellipsize(label, font, l.Width - 2 * l.Margin - size * 2);
        var width = font.MeasureText(text) + size * 1.6f;
        var height = size * 2f;
        using var bg = new SKPaint { Color = ink.WithAlpha(40), IsAntialias = true };
        c.DrawRoundRect(new SKRect(l.Margin, top, l.Margin + width, top + height), height / 2, height / 2, bg);
        using var paint = new SKPaint { Color = ink, IsAntialias = true };
        c.DrawText(text, l.Margin + size * 0.8f, top + height / 2 + size * 0.36f, SKTextAlign.Left, font, paint);
        return top + height;
    }

    private static void DrawFooter(SKCanvas c, SocialBrand brand, Layout l, float top)
    {
        using var band = new SKPaint { Color = SKColors.White, IsAntialias = true };
        c.DrawRect(0, top, l.Width, l.Footer, band);
        var accent = ParseColor(brand.AccentColor);
        using var stripe = new SKPaint { Color = Luminance(accent) > 0.8 ? new SKColor(0x1f, 0x29, 0x37) : accent };
        c.DrawRect(0, top, l.Width, l.Footer * 0.06f, stripe);

        var dark = new SKColor(0x1f, 0x29, 0x37);
        var nameSize = l.Footer * 0.2f;
        var lineSize = l.Footer * 0.15f;
        var maxWidth = l.Width - 2 * l.Margin;
        using var nameFont = new SKFont(Bold.Value, nameSize);
        using var lineFont = new SKFont(Regular.Value, lineSize);
        using var namePaint = new SKPaint { Color = dark, IsAntialias = true };
        using var linePaint = new SKPaint { Color = dark.WithAlpha(190), IsAntialias = true };

        var handle = string.IsNullOrWhiteSpace(brand.Handle) ? null : brand.Handle!.Trim();
        var handleWidth = handle is null ? 0 : Math.Min(lineFont.MeasureText(handle), maxWidth * 0.45f);
        var leftWidth = maxWidth - (handle is null ? 0 : handleWidth + l.Margin * 0.5f);

        var baseY = top + l.Footer * 0.48f;
        c.DrawText(Ellipsize(brand.Name, nameFont, leftWidth), l.Margin, baseY, SKTextAlign.Left, nameFont, namePaint);
        var susep = string.IsNullOrWhiteSpace(brand.Susep) ? "Corretora de seguros" : $"Corretora de seguros · SUSEP nº {brand.Susep!.Trim()}";
        c.DrawText(Ellipsize(susep, lineFont, leftWidth), l.Margin, baseY + lineSize * 1.5f, SKTextAlign.Left, lineFont, linePaint);
        if (handle is not null)
        {
            c.DrawText(Ellipsize(handle, lineFont, handleWidth), l.Width - l.Margin, baseY + lineSize * 0.75f, SKTextAlign.Right, lineFont, namePaint);
        }
    }

    private static (float Size, IReadOnlyList<string> Lines) FitHeadline(string text, float maxWidth, float maxHeight, Layout l)
    {
        for (var size = l.HeadlineMax; size >= l.HeadlineMin; size -= 4)
        {
            using var font = new SKFont(Bold.Value, size);
            var lines = Wrap(text, font, maxWidth);
            if (lines.Count <= l.HeadlineLines && lines.Count * size * 1.12f <= maxHeight)
            {
                return (size, lines);
            }
        }

        using var smallest = new SKFont(Bold.Value, l.HeadlineMin);
        var cut = Wrap(text, smallest, maxWidth).Take(l.HeadlineLines).ToList();
        if (cut.Count > 0)
        {
            cut[^1] = Ellipsize(cut[^1] + "…", smallest, maxWidth);
        }

        return (l.HeadlineMin, cut);
    }

    /// <summary>Quebra por palavras; palavra maior que a linha e cortada.</summary>
    internal static List<string> Wrap(string text, SKFont font, float maxWidth)
    {
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (font.MeasureText(candidate) <= maxWidth)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                lines.Add(current);
            }

            current = font.MeasureText(word) <= maxWidth ? word : Ellipsize(word, font, maxWidth);
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private static string Ellipsize(string text, SKFont font, float maxWidth)
    {
        if (font.MeasureText(text) <= maxWidth)
        {
            return text;
        }

        var t = text;
        while (t.Length > 1 && font.MeasureText(t + "…") > maxWidth)
        {
            t = t[..^1];
        }

        return t.TrimEnd() + "…";
    }

    private static SKColor ParseColor(string? hex) =>
        SKColor.TryParse(hex ?? string.Empty, out var color) ? color : SKColor.Parse(Domain.Settings.BrokerSite.DefaultAccent);

    private static SKColor Shade(SKColor c, float factor) =>
        new((byte)(c.Red * factor), (byte)(c.Green * factor), (byte)(c.Blue * factor));

    /// <summary>Luminancia relativa (WCAG), 0 = preto, 1 = branco.</summary>
    internal static double Luminance(SKColor c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.Red) + 0.7152 * Channel(c.Green) + 0.0722 * Channel(c.Blue);
    }

    private static SKTypeface LoadFont(string file)
    {
        var stream = typeof(PostArtRenderer).Assembly.GetManifestResourceStream($"Vitta.Infrastructure.Social.Fonts.{file}")
            ?? throw new InvalidOperationException($"Fonte {file} não embutida.");
        return SKTypeface.FromStream(stream) ?? throw new InvalidOperationException($"Fonte {file} inválida.");
    }
}
