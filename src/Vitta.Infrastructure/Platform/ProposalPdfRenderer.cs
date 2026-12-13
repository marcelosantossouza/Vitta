using SkiaSharp;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Platform;

namespace Vitta.Infrastructure.Platform;

/// <summary>PDF da proposta (uma pagina A4) desenhado com SkiaSharp, com as mesmas fontes das artes das redes.</summary>
internal sealed class ProposalPdfRenderer : IProposalPdfRenderer
{
    private const float W = 595, H = 842, M = 48;
    private static readonly SKColor Green = SKColor.Parse("#0f6e5c");
    private static readonly SKColor GreenSoft = SKColor.Parse("#e7f3f0");
    private static readonly SKColor Ink = SKColor.Parse("#111827");
    private static readonly SKColor Muted = SKColor.Parse("#6b7280");
    private static readonly SKColor Line = SKColor.Parse("#e5e7eb");

    private static readonly Lazy<SKTypeface> Bold = new(() => Font("Poppins-Bold.ttf"));
    private static readonly Lazy<SKTypeface> Medium = new(() => Font("Poppins-Medium.ttf"));
    private static readonly Lazy<SKTypeface> Regular = new(() => Font("Poppins-Regular.ttf"));

    public byte[] Render(ProposalDocument d)
    {
        using var stream = new MemoryStream();
        using (var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = $"Proposta Vitta {d.Number}", Author = "Vitta", Creator = "Vitta" }))
        {
            var c = doc.BeginPage(W, H);
            Draw(c, d);
            doc.EndPage();
            doc.Close();
        }

        return stream.ToArray();
    }

    private static void Draw(SKCanvas c, ProposalDocument d)
    {
        var t = d.Terms;

        // Faixa do topo
        using (var band = new SKPaint { Color = Green })
        {
            c.DrawRect(0, 0, W, 112, band);
        }

        Text(c, "Vitta", M, 58, Bold.Value, 28, SKColors.White);
        Text(c, "Gestão de carteira para corretoras de seguro de vida", M, 82, Regular.Value, 10, SKColors.White.WithAlpha(220));
        TextRight(c, "PROPOSTA COMERCIAL", W - M, 52, Medium.Value, 9, SKColors.White.WithAlpha(200));
        TextRight(c, $"Nº {d.Number}", W - M, 74, Bold.Value, 16, SKColors.White);

        var y = 150f;
        Text(c, "Para", M, y, Medium.Value, 9, Muted);
        Text(c, d.BrokerName, M, y + 20, Bold.Value, 18, Ink);
        Text(c, $"A/C {d.ContactName}", M, y + 38, Regular.Value, 10, Muted);
        TextRight(c, $"Emitida em {d.IssuedOn:dd/MM/yyyy}", W - M, y, Regular.Value, 9, Muted);
        TextRight(c, $"Válida até {d.ValidUntil:dd/MM/yyyy}", W - M, y + 16, Medium.Value, 10, Ink);

        // Caixa do plano
        y += 66;
        var box = new SKRect(M, y, W - M, y + 112);
        using (var fill = new SKPaint { Color = GreenSoft, IsAntialias = true })
        {
            c.DrawRoundRect(box, 12, 12, fill);
        }

        Text(c, $"Plano {d.Plan.Name}", M + 20, y + 32, Bold.Value, 20, Green);
        if (!string.IsNullOrWhiteSpace(d.Plan.Tagline))
        {
            Text(c, d.Plan.Tagline!, M + 20, y + 52, Regular.Value, 10, Muted);
        }

        var annual = t.Cycle == BillingCycle.Annual;
        var big = ProposalMath.Money(annual ? t.AnnualTotal : t.MonthlyTotal);
        Text(c, big, M + 20, y + 92, Bold.Value, 30, Ink);
        var bigWidth = Measure(big, Bold.Value, 30);
        Text(c, annual ? "/ano" : "/mês", M + 24 + bigWidth, y + 92, Regular.Value, 12, Muted);
        if (t.Founder)
        {
            TextRight(c, "PREÇO DE FUNDADOR", box.Right - 20, y + 32, Bold.Value, 9, Green);
            TextRight(c, $"garantido por {t.FounderMonths} meses", box.Right - 20, y + 48, Regular.Value, 9, Muted);
        }

        TextRight(c, $"{t.TrialDays} dias de teste grátis", box.Right - 20, y + 92, Medium.Value, 11, Green);

        // Investimento
        y = box.Bottom + 36;
        Text(c, "Investimento", M, y, Bold.Value, 13, Ink);
        y += 12;
        var rows = new List<(string, string)> { (t.Founder ? "Mensalidade (fundador)" : "Mensalidade do plano", ProposalMath.Money(t.MonthlyPrice)) };
        if (t.ExtraUsers > 0)
        {
            rows.Add(($"{t.ExtraUsers} usuário(s) extra(s) × {ProposalMath.Money(t.ExtraUserPrice)}", ProposalMath.Money(t.ExtraUsers * t.ExtraUserPrice)));
        }

        rows.Add(("Total por mês", ProposalMath.Money(t.MonthlyTotal)));
        rows.Add(($"Plano anual (paga {t.AnnualMonthsCharged} meses e usa 12)", ProposalMath.Money(t.AnnualTotal)));
        rows.Add(("Implantação (uma vez)", t.SetupFee > 0 ? ProposalMath.Money(t.SetupFee) : "grátis"));
        rows.Add(("Forma escolhida", annual ? "Anual" : "Mensal"));
        foreach (var (label, value) in rows)
        {
            y += 24;
            Text(c, label, M, y, Regular.Value, 10.5f, Ink);
            TextRight(c, value, W - M, y, Medium.Value, 10.5f, Ink);
            using var line = new SKPaint { Color = Line, StrokeWidth = 0.8f };
            c.DrawLine(M, y + 9, W - M, y + 9, line);
        }

        // Incluido
        y += 44;
        Text(c, "O que está incluído", M, y, Bold.Value, 13, Ink);
        var items = new List<string>
        {
            Capitalize(d.PolicyLimit),
            $"{d.Plan.IncludedUsers} usuários (extra {ProposalMath.Money(d.Plan.ExtraUserPrice)}/mês)",
            $"Análise da carteira com IA {(d.Plan.AnalysisFrequency == AnalysisFrequency.Monthly ? "mensal" : "semanal")}",
            "Carteira mês a mês, perdas e comissão",
        };
        items.AddRange(d.ModuleLabels.Where(m => !m.StartsWith("Análise da carteira", StringComparison.Ordinal)));
        var colW = (W - 2 * M) / 2;
        for (var i = 0; i < items.Count; i++)
        {
            var x = M + (i % 2) * colW;
            var iy = y + 26 + (i / 2) * 22;
            using (var dot = new SKPaint { Color = Green, IsAntialias = true })
            {
                c.DrawCircle(x + 4, iy - 3.5f, 3, dot);
            }

            Text(c, Fit(items[i], Regular.Value, 10, colW - 22), x + 14, iy, Regular.Value, 10, Ink);
        }

        y += 26 + ((items.Count + 1) / 2) * 22 + 20;
        Text(c, "Como começar", M, y, Bold.Value, 13, Ink);
        var steps = new[] { "Aceite a proposta pelo link.", "Receba o acesso por e-mail e crie sua senha.", $"Use tudo liberado por {t.TrialDays} dias; a Vitta ajuda na implantação." };
        for (var i = 0; i < steps.Length; i++)
        {
            var sy = y + 26 + i * 22;
            Text(c, $"{i + 1}.", M, sy, Bold.Value, 10, Green);
            Text(c, steps[i], M + 16, sy, Regular.Value, 10, Ink);
        }

        if (!string.IsNullOrWhiteSpace(t.Notes))
        {
            var ny = y + 26 + steps.Length * 22 + 12;
            Text(c, "Observações", M, ny, Bold.Value, 11, Ink);
            foreach (var (line, i) in Wrap(t.Notes!, Regular.Value, 9.5f, W - 2 * M).Take(4).Select((l, i) => (l, i)))
            {
                Text(c, line, M, ny + 18 + i * 14, Regular.Value, 9.5f, Muted);
            }
        }

        // Rodape
        using (var line = new SKPaint { Color = Line, StrokeWidth = 1 })
        {
            c.DrawLine(M, H - 64, W - M, H - 64, line);
        }

        var policies = d.ActivePolicies.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        Text(c, $"Base: {policies} apólices ativas e {d.Users} usuário(s) informados.", M, H - 44, Regular.Value, 8.5f, Muted);
        if (!string.IsNullOrWhiteSpace(d.Link))
        {
            Text(c, Fit(d.Link!, Medium.Value, 8.5f, W - 2 * M), M, H - 30, Medium.Value, 8.5f, Green);
        }
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static SKFont MakeFont(SKTypeface face, float size) => new(face, size) { Subpixel = true };

    private static float Measure(string text, SKTypeface face, float size)
    {
        using var font = MakeFont(face, size);
        return font.MeasureText(text);
    }

    private static void Text(SKCanvas c, string text, float x, float y, SKTypeface face, float size, SKColor color)
    {
        using var font = MakeFont(face, size);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        c.DrawText(text, x, y, SKTextAlign.Left, font, paint);
    }

    private static void TextRight(SKCanvas c, string text, float right, float y, SKTypeface face, float size, SKColor color)
    {
        using var font = MakeFont(face, size);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        c.DrawText(text, right, y, SKTextAlign.Right, font, paint);
    }

    private static string Fit(string text, SKTypeface face, float size, float max)
    {
        if (Measure(text, face, size) <= max)
        {
            return text;
        }

        while (text.Length > 1 && Measure(text + "…", face, size) > max)
        {
            text = text[..^1];
        }

        return text + "…";
    }

    private static IEnumerable<string> Wrap(string text, SKTypeface face, float size, float max)
    {
        foreach (var paragraph in text.Replace("\r", string.Empty).Split('\n'))
        {
            var line = string.Empty;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : $"{line} {word}";
                if (Measure(candidate, face, size) > max && line.Length > 0)
                {
                    yield return line;
                    line = word;
                }
                else
                {
                    line = candidate;
                }
            }

            if (line.Length > 0)
            {
                yield return line;
            }
        }
    }

    private static SKTypeface Font(string file)
    {
        var stream = typeof(ProposalPdfRenderer).Assembly.GetManifestResourceStream($"Vitta.Infrastructure.Social.Fonts.{file}")
            ?? throw new InvalidOperationException($"Fonte {file} não embutida.");
        return SKTypeface.FromStream(stream) ?? throw new InvalidOperationException($"Fonte {file} inválida.");
    }
}
