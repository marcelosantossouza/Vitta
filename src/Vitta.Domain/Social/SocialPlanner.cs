using System.Globalization;

namespace Vitta.Domain.Social;

public sealed record SocialTopic(SocialTopicKind Kind, string Label, Guid? InsurerId = null);

public sealed record SocialSlot(DateOnly Date, TimeOnly Time, SocialTopic Topic);

/// <summary>Monta o calendario: em que dias postar e sobre o que, a partir das preferencias da corretora.</summary>
public static class SocialPlanner
{
    /// <param name="today">Hoje (Brasilia).</param>
    /// <param name="nowTime">Hora atual (Brasilia): o horario de hoje so entra se ainda nao passou.</param>
    /// <param name="days">Quantos dias a frente, contando hoje.</param>
    /// <param name="busyDates">Dias que ja tem post (nao descartado): nunca dois no mesmo dia.</param>
    /// <param name="recentTopics">Assuntos dos ultimos posts, do mais recente ao mais antigo: evita repetir.</param>
    /// <param name="max">Limite de posts gerados de uma vez.</param>
    /// <param name="specialDates">Datas comemorativas que ainda nao tem post: entram sempre (qualquer dia da semana,
    /// fora da conta por semana) e o post regular nao cai nesse dia.</param>
    public static IReadOnlyList<SocialSlot> Plan(
        SocialSettings settings, IReadOnlyList<SocialTopic> topics, DateOnly today, TimeOnly nowTime, int days,
        IReadOnlyCollection<DateOnly> busyDates, IReadOnlyList<string> recentTopics, int max = 30,
        IReadOnlyList<SpecialDate>? specialDates = null)
    {
        if (days <= 0)
        {
            return [];
        }

        var last = today.AddDays(days - 1);
        var specials = (specialDates ?? [])
            .Where(s => s.Date >= today && s.Date <= last && !(s.Date == today && settings.PostTime <= nowTime))
            .Take(max)
            .Select(s => new SocialSlot(s.Date, settings.PostTime, new SocialTopic(SocialTopicKind.SpecialDate, s.Label)))
            .ToList();
        var specialDays = specials.Select(s => s.Date).ToHashSet();
        if (topics.Count == 0)
        {
            return specials;
        }

        var weekdays = settings.Weekdays.ToHashSet();
        var perWeek = busyDates.GroupBy(WeekKey).ToDictionary(g => g.Key, g => g.Count());
        var dates = new List<DateOnly>();
        for (var i = 0; i < days && dates.Count + specials.Count < max; i++)
        {
            var date = today.AddDays(i);
            if (!weekdays.Contains(date.DayOfWeek) || busyDates.Contains(date) || specialDays.Contains(date)
                || (date == today && settings.PostTime <= nowTime))
            {
                continue;
            }

            var week = WeekKey(date);
            if (perWeek.GetValueOrDefault(week) >= settings.PostsPerWeek)
            {
                continue;
            }

            perWeek[week] = perWeek.GetValueOrDefault(week) + 1;
            dates.Add(date);
        }

        var queue = OrderByLeastRecent(topics, recentTopics);
        return dates.Select((d, i) => new SocialSlot(d, settings.PostTime, queue[i % queue.Count]))
            .Concat(specials)
            .OrderBy(s => s.Date)
            .ToList();
    }

    /// <summary>Nunca usados primeiro (na ordem original), depois os usados ha mais tempo.</summary>
    public static IReadOnlyList<SocialTopic> OrderByLeastRecent(IReadOnlyList<SocialTopic> topics, IReadOnlyList<string> recentTopics) =>
        topics
            .Select((t, i) => (Topic: t, Index: i, LastUse: IndexOf(recentTopics, t.Label)))
            .OrderBy(x => x.LastUse < 0 ? 0 : 1)
            .ThenByDescending(x => x.LastUse)
            .ThenBy(x => x.Index)
            .Select(x => x.Topic)
            .ToList();

    private static int IndexOf(IReadOnlyList<string> list, string label)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], label, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static int WeekKey(DateOnly d)
    {
        var dt = d.ToDateTime(TimeOnly.MinValue);
        return ISOWeek.GetYear(dt) * 100 + ISOWeek.GetWeekOfYear(dt);
    }
}
