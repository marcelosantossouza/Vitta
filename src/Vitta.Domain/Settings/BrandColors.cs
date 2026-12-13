using System.Globalization;
using System.Text.RegularExpressions;
using Vitta.Domain.Common;

namespace Vitta.Domain.Settings;

/// <summary>Uma cor sugerida para a marca da corretora.</summary>
public sealed record BrandColorOption(string Name, string Hex);

/// <summary>
/// Cor da marca da corretora (site e topo do menu). Sugestoes que nao se confundem com o verde do Vitta e checagem de
/// contraste: o texto branco em cima da cor precisa ficar legivel.
/// </summary>
public static partial class BrandColors
{
    /// <summary>Verde do Vitta (marca da plataforma): nao e mais o padrao das corretoras.</summary>
    public const string VittaGreen = "#0f6e5c";

    /// <summary>Padrao de quem ainda nao escolheu: azul (bem diferente do verde do Vitta).</summary>
    public const string Default = "#1d4ed8";

    /// <summary>Contraste minimo do texto branco sobre a cor (WCAG para texto grande / botoes).</summary>
    public const double MinContrast = 3.0;

    /// <summary>Contraste recomendado (WCAG AA para texto normal).</summary>
    public const double GoodContrast = 4.5;

    public static readonly IReadOnlyList<BrandColorOption> Suggestions =
    [
        new("Azul", "#1d4ed8"),
        new("Marinho", "#1e3a8a"),
        new("Roxo", "#6d28d9"),
        new("Vinho", "#9f1239"),
        new("Vermelho", "#b91c1c"),
        new("Laranja", "#c2410c"),
        new("Marrom", "#92400e"),
        new("Magenta", "#be185d"),
        new("Grafite", "#334155"),
        new("Índigo", "#4338ca"),
    ];

    public static bool IsValid(string? hex) => hex is not null && HexPattern().IsMatch(hex);

    /// <summary>Contraste entre o branco e a cor (1 a 21).</summary>
    public static double ContrastWithWhite(string hex)
    {
        var l = Luminance(hex);
        return 1.05 / (l + 0.05);
    }

    /// <summary>Parecida demais com o verde do Vitta (fica parecendo o Vitta).</summary>
    /// <remarks>Verde-azulado saturado (matiz perto da do Vitta); cinzas e outras cores nao contam.</remarks>
    public static bool LooksLikeVitta(string hex)
    {
        var (h, sat) = HueSaturation(hex);
        var (vh, _) = HueSaturation(VittaGreen);
        var diff = Math.Abs(h - vh);
        return sat >= 0.35 && Math.Min(diff, 360 - diff) <= 30;
    }

    private static (double Hue, double Saturation) HueSaturation(string hex)
    {
        var (r, g, b) = Rgb(hex);
        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var delta = max - min;
        if (delta == 0)
        {
            return (0, 0);
        }

        var hue = max == rf ? 60 * (((gf - bf) / delta) % 6) : max == gf ? 60 * (((bf - rf) / delta) + 2) : 60 * (((rf - gf) / delta) + 4);
        if (hue < 0)
        {
            hue += 360;
        }

        var lightness = (max + min) / 2;
        var saturation = delta / (1 - Math.Abs(2 * lightness - 1));
        return (hue, saturation);
    }

    /// <summary>Valida e normaliza (#RRGGBB minusculo). Clara demais para texto branco e recusada.</summary>
    public static Result<string> Normalize(string? value)
    {
        var hex = value?.Trim().ToLowerInvariant();
        if (!IsValid(hex))
        {
            return Error.Validation("Brand.InvalidColor", "Cor inválida (use o formato #RRGGBB).");
        }

        if (ContrastWithWhite(hex!) < MinContrast)
        {
            return Error.Validation("Brand.LowContrast", "Cor clara demais: o texto branco em cima dela fica ilegível. Escolha um tom mais escuro.");
        }

        return hex!;
    }

    private static (int R, int G, int B) Rgb(string hex) => (
        int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber),
        int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber),
        int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber));

    private static double Luminance(string hex)
    {
        var (r, g, b) = Rgb(hex);
        static double C(int v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * C(r) + 0.7152 * C(g) + 0.0722 * C(b);
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexPattern();
}
