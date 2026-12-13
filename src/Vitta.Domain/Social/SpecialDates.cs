namespace Vitta.Domain.Social;

/// <summary>Data comemorativa do calendario (Natal, Ano Novo, Dia das Maes...): vira post proprio na geracao.</summary>
public sealed record SpecialDate(DateOnly Date, string Label, string Hint);

/// <summary>Mesmas datas do calendario do front (special-dates.ts). Manter as duas listas iguais.</summary>
public static class SpecialDates
{
    public static IReadOnlyList<SpecialDate> ForYear(int year) =>
    [
        new(new DateOnly(year, 1, 1), "Ano Novo", "mensagem de feliz ano novo da corretora para os clientes"),
        new(new DateOnly(year, 3, 8), "Dia da Mulher", "homenagem as mulheres, sem estereotipos"),
        new(Easter(year), "Páscoa", "mensagem de feliz Pascoa, renovacao e familia"),
        new(NthSunday(year, 5, 2), "Dia das Mães", "homenagem as maes e ao cuidado com a familia"),
        new(NthSunday(year, 8, 2), "Dia dos Pais", "homenagem aos pais e ao cuidado com a familia"),
        new(new DateOnly(year, 9, 15), "Dia do Cliente", "agradecimento aos clientes pela confianca"),
        new(new DateOnly(year, 10, 1), "Outubro Rosa", "conscientizacao sobre o cancer de mama: prevencao e exames, sem medo"),
        new(new DateOnly(year, 10, 12), "Dia das Crianças", "mensagem de Dia das Criancas e o futuro da familia"),
        new(new DateOnly(year, 11, 1), "Novembro Azul", "conscientizacao sobre a saude do homem: prevencao e exames, sem medo"),
        new(new DateOnly(year, 12, 25), "Natal", "mensagem de feliz Natal da corretora para os clientes"),
    ];

    /// <summary>Datas de <paramref name="from"/> a <paramref name="to"/>, inclusive.</summary>
    public static IReadOnlyList<SpecialDate> Between(DateOnly from, DateOnly to) =>
        Enumerable.Range(from.Year, to.Year - from.Year + 1)
            .SelectMany(ForYear)
            .Where(d => d.Date >= from && d.Date <= to)
            .OrderBy(d => d.Date)
            .ToList();

    private static DateOnly NthSunday(int year, int month, int n)
    {
        var first = new DateOnly(year, month, 1);
        return first.AddDays(((7 - (int)first.DayOfWeek) % 7) + (n - 1) * 7);
    }

    /// <summary>Domingo de Pascoa (Meeus/Jones/Butcher).</summary>
    private static DateOnly Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = ((h + l - 7 * m + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }
}
