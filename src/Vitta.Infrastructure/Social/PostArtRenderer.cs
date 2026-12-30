using System.Globalization;
using SkiaSharp;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Social;

namespace Vitta.Infrastructure.Social;

/// <summary>
/// Arte do post com a marca da corretora: fundo na cor principal, logo, assunto, titulo grande, subtitulo e rodape com
/// nome + SUSEP. Fontes Poppins (OFL) embutidas: o container da API nao tem fontes instaladas.
/// O texto fica branco ou escuro conforme o contraste com a cor escolhida.
/// Com foto: a foto ocupa a maior parte da arte, limpa (so o logo por cima), e o texto fica num painel escuro na cor da
/// marca, embaixo. O painel tem so a altura do texto. Letras grandes: a arte e vista no celular, tambem por idosos (#36).
/// </summary>
internal sealed class PostArtRenderer : IPostArtRenderer
{
    private static readonly Lazy<SKTypeface> Bold = new(() => LoadFont("Poppins-Bold.ttf"));
    private static readonly Lazy<SKTypeface> Medium = new(() => LoadFont("Poppins-Medium.ttf"));
    private static readonly Lazy<SKTypeface> Regular = new(() => LoadFont("Poppins-Regular.ttf"));

    private sealed record Layout(int Width, int Height, float Margin, float HeadlineMax, float HeadlineMin, int HeadlineLines, float Subtitle, float Footer, float PhotoText);

    private static readonly Layout Feed = new(1080, 1350, 72, 108, 60, 5, 50, 164, 0.30f);
    private static readonly Layout Google = new(1200, 900, 64, 92, 52, 4, 44, 138, 0.36f);

    private static readonly Layout Link = new(1200, 900, 56, 128, 76, 2, 40, 0, 0);

    public byte[] Render(PostArtSpec spec, PostArtVariant variant)
    {
        var l = variant switch { PostArtVariant.Google => Google, PostArtVariant.Link => Link, _ => Feed };
        var accent = ParseColor(spec.Brand.AccentColor);
        using var photo = spec.Photo is { Length: > 0 } photoBytes ? SKImage.FromEncodedData(photoBytes) : null;
        var light = Luminance(accent) > 0.55; // fundo claro -> texto escuro
        var ink = light ? new SKColor(0x1f, 0x29, 0x37) : SKColors.White;

        var info = new SKImageInfo(l.Width, l.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;

        if (variant == PostArtVariant.Link)
        {
            DrawLink(c, spec, l, photo, accent);
            return Encode(surface);
        }

        if (photo is not null)
        {
            DrawWithPhoto(c, spec, l, photo, accent);
            return Encode(surface);
        }

        DrawBackground(c, l, accent);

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
            y += free * 0.4f;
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
        return Encode(surface);
    }

    private static byte[] Encode(SKSurface surface)
    {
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

        // O WhatsApp ignora miniatura pesada: baixa a qualidade ate ficar leve.
        byte[] jpg = [];
        foreach (var quality in new[] { 84, 74, 64, 50 })
        {
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            jpg = data.ToArray();
            if (jpg.Length <= 280_000)
            {
                break;
            }
        }

        return jpg;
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

    /// <summary>
    /// Foto em cima (sem camada de cor) e texto num painel escuro embaixo. O texto e medido antes: a foto fica com toda a
    /// altura que sobra e e enquadrada nessa area, para o assunto dela nao ficar atras do texto.
    /// </summary>
    private static void DrawWithPhoto(SKCanvas c, PostArtSpec spec, Layout l, SKImage photo, SKColor accent)
    {
        var footerTop = l.Height - l.Footer;
        var maxWidth = l.Width - 2 * l.Margin;
        var gap = l.Subtitle * 0.35f;
        // Subtitulo longo diminui um pouco para caber em duas linhas; so depois disso usa a terceira.
        var subtitleSize = l.Subtitle;
        using var subtitleFont = new SKFont(Medium.Value, subtitleSize);
        List<string> subtitle = string.IsNullOrWhiteSpace(spec.Subtitle) ? [] : Wrap(spec.Subtitle!, subtitleFont, maxWidth);
        while (subtitle.Count > 2 && subtitleSize > l.Subtitle * 0.84f)
        {
            subtitleSize -= 2;
            subtitleFont.Size = subtitleSize;
            subtitle = Wrap(spec.Subtitle!, subtitleFont, maxWidth);
        }

        subtitle = Clip(subtitle, 3, subtitleFont, maxWidth);
        var subtitleHeight = subtitle.Count == 0 ? 0 : gap + subtitle.Count * subtitleSize * 1.3f;
        var (size, lines) = FitHeadline(spec.Headline, maxWidth, l.Height * l.PhotoText - subtitleHeight, l);
        var lineHeight = size * 1.12f;
        var pad = l.Margin * 0.4f;
        var textTop = footerTop - pad - subtitleHeight - lines.Count * lineHeight;
        var photoBottom = textTop - pad * 0.4f;

        // Cor clara (amarelo, branco) escurecida fica "suja": usa um quase preto neutro.
        var dark = Luminance(accent) > 0.4 ? new SKColor(0x11, 0x18, 0x27) : Shade(accent, 0.42f);
        c.Clear(dark);
        var scale = Math.Max((float)l.Width / photo.Width, photoBottom / photo.Height);
        var w = photo.Width * scale;
        var h = photo.Height * scale;
        c.Save();
        c.ClipRect(new SKRect(0, 0, l.Width, photoBottom));
        var top = (photoBottom - h) * 0.35f; // rostos costumam ficar na parte de cima da foto
        c.DrawImage(photo, new SKRect((l.Width - w) / 2, top, (l.Width + w) / 2, top + h),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        c.Restore();

        // Passagem suave da foto para o painel.
        var fadeHeight = l.Height * 0.055f;
        using (var fade = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, photoBottom - fadeHeight), new SKPoint(0, photoBottom),
                [dark.WithAlpha(0), dark], SKShaderTileMode.Clamp),
        })
        {
            c.DrawRect(0, photoBottom - fadeHeight, l.Width, fadeHeight + 1, fade);
        }

        if (spec.Logo is { Length: > 0 })
        {
            DrawLogo(c, spec, l, l.Margin * 0.6f, SKColors.White, 0.7f);
        }

        var y = textTop;
        using (var font = new SKFont(Bold.Value, size))
        using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
        {
            foreach (var line in lines)
            {
                y += lineHeight;
                c.DrawText(line, l.Margin, y - size * 0.22f, SKTextAlign.Left, font, paint);
            }
        }

        y += gap;
        using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(235), IsAntialias = true })
        {
            foreach (var line in subtitle)
            {
                y += subtitleSize * 1.3f;
                c.DrawText(line, l.Margin, y - subtitleSize * 0.3f, SKTextAlign.Left, subtitleFont, paint);
            }
        }

        DrawFooter(c, spec.Brand, l, footerTop);
    }

    /// <summary>
    /// Miniatura do link no WhatsApp (#37): aparece pequena na conversa e o WhatsApp ja escreve o titulo e o subtitulo
    /// embaixo. Por isso a foto ocupa a imagem inteira, com o titulo bem grande e uma linha com o nome e o SUSEP.
    /// </summary>
    private static void DrawLink(SKCanvas c, PostArtSpec spec, Layout l, SKImage? photo, SKColor accent)
    {
        var maxWidth = l.Width - 2 * l.Margin;
        var size = l.HeadlineMax;
        using var font = new SKFont(Bold.Value, size);
        var lines = Wrap(spec.Headline, font, maxWidth);
        while (lines.Count > l.HeadlineLines && size > l.HeadlineMin)
        {
            size -= 4;
            font.Size = size;
            lines = Wrap(spec.Headline, font, maxWidth);
        }

        lines = Clip(lines, 3, font, maxWidth);
        var lineHeight = size * 1.1f;
        var brandY = l.Height - l.Margin * 0.7f;
        var textTop = brandY - l.Subtitle * 1.5f - lines.Count * lineHeight;

        SKColor ink;
        if (photo is null)
        {
            DrawBackground(c, l, accent);
            ink = Luminance(accent) > 0.55 ? new SKColor(0x1f, 0x29, 0x37) : SKColors.White;
        }
        else
        {
            var scale = Math.Max((float)l.Width / photo.Width, (float)l.Height / photo.Height);
            var (w, h) = (photo.Width * scale, photo.Height * scale);
            var top = (l.Height - h) * 0.35f;
            c.DrawImage(photo, new SKRect((l.Width - w) / 2, top, (l.Width + w) / 2, top + h), new SKSamplingOptions(SKCubicResampler.Mitchell));

            // So atras do texto; o resto da foto fica sem nada por cima.
            var dark = Luminance(accent) > 0.4 ? new SKColor(0x11, 0x18, 0x27) : Shade(accent, 0.3f);
            var from = textTop - l.Height * 0.12f;
            using var fade = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(new SKPoint(0, from), new SKPoint(0, l.Height),
                    [dark.WithAlpha(0), dark.WithAlpha(185), dark.WithAlpha(235)], [0f, 0.35f, 1f], SKShaderTileMode.Clamp),
            };
            c.DrawRect(0, from, l.Width, l.Height - from, fade);
            ink = SKColors.White;
        }

        if (spec.Logo is { Length: > 0 })
        {
            DrawLogo(c, spec, l, l.Margin * 0.7f, ink, 0.85f);
        }

        using var paint = new SKPaint { Color = ink, IsAntialias = true };
        var y = textTop;
        foreach (var line in lines)
        {
            y += lineHeight;
            c.DrawText(line, l.Margin, y - size * 0.2f, SKTextAlign.Left, font, paint);
        }

        // O numero do SUSEP nunca e cortado: se nao couber, encurta o nome.
        using var brandFont = new SKFont(Medium.Value, l.Subtitle);
        var susep = string.IsNullOrWhiteSpace(spec.Brand.Susep) ? string.Empty : $" · SUSEP nº {spec.Brand.Susep!.Trim()}";
        var name = Ellipsize(spec.Brand.Name, brandFont, maxWidth - brandFont.MeasureText(susep));
        c.DrawText(name + susep, l.Margin, brandY, SKTextAlign.Left, brandFont, paint);
    }

    /// <summary>Limita as linhas; a ultima ganha reticencias quando sobra texto.</summary>
    private static List<string> Clip(List<string> lines, int max, SKFont font, float maxWidth)
    {
        if (lines.Count <= max)
        {
            return lines;
        }

        var cut = lines.Take(max).ToList();
        cut[^1] = Ellipsize(cut[^1] + "…", font, maxWidth);
        return cut;
    }

    /// <summary>Devolve onde o bloco do topo termina (y).</summary>
    private static float DrawLogo(SKCanvas c, PostArtSpec spec, Layout l, float top, SKColor ink, float logoScale = 1f)
    {
        using var decoded = spec.Logo is { Length: > 0 } bytes ? SKBitmap.Decode(bytes) : null;
        if (decoded is not null && decoded.Width > 0 && decoded.Height > 0)
        {
            // Logo enviado com margem (branca, transparente ou um quadro de outra cor) ficava pequenino: corta as
            // bordas lisas e usa a cor delas no cartao, para o logo ocupar o cartao inteiro.
            var (area, background) = LogoContent(decoded);
            using var logo = SKImage.FromBitmap(decoded);
            var maxW = l.Width * 0.46f * logoScale;
            var maxH = l.Height * 0.13f * logoScale;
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
        var size = l.Subtitle * 0.7f;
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
        var nameSize = l.Footer * 0.27f;
        var lineSize = l.Footer * 0.195f;
        var maxWidth = l.Width - 2 * l.Margin;
        using var nameFont = new SKFont(Bold.Value, nameSize);
        using var lineFont = new SKFont(Regular.Value, lineSize);
        using var namePaint = new SKPaint { Color = dark, IsAntialias = true };
        using var linePaint = new SKPaint { Color = dark.WithAlpha(190), IsAntialias = true };

        var handle = string.IsNullOrWhiteSpace(brand.Handle) ? null : brand.Handle!.Trim();
        var handleWidth = handle is null ? 0 : Math.Min(lineFont.MeasureText(handle), maxWidth * 0.45f);
        var leftWidth = maxWidth - (handle is null ? 0 : handleWidth + l.Margin * 0.5f);

        // O registro SUSEP usa a linha inteira: nunca pode aparecer cortado. A rede social fica na linha do nome.
        var baseY = top + l.Footer * 0.46f;
        c.DrawText(Ellipsize(brand.Name, nameFont, leftWidth), l.Margin, baseY, SKTextAlign.Left, nameFont, namePaint);
        var susep = string.IsNullOrWhiteSpace(brand.Susep) ? "Corretora de seguros" : $"Corretora de seguros · SUSEP nº {brand.Susep!.Trim()}";
        c.DrawText(Ellipsize(susep, lineFont, maxWidth), l.Margin, baseY + lineSize * 1.5f, SKTextAlign.Left, lineFont, linePaint);
        if (handle is not null)
        {
            c.DrawText(Ellipsize(handle, lineFont, handleWidth), l.Width - l.Margin, baseY, SKTextAlign.Right, lineFont, namePaint);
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
