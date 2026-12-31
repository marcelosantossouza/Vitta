using Vitta.Domain.Common;

namespace Vitta.Domain.Clients;

/// <summary>Ocasiao de uma mensagem para o cliente.</summary>
public enum MessageOccasion
{
    Birthday = 1,
    Christmas = 2,
    NewYear = 3,
}

/// <summary>Por onde a mensagem saiu. WhatsApp = enviado pelo proprio corretor com um toque (sem API).</summary>
public enum MessageChannel
{
    WhatsApp = 1,
    Email = 2,
    Sms = 3,
}

public enum MessageStatus
{
    Sent = 1,
    /// <summary>O endereco do cliente foi recusado (nao tenta de novo no mesmo ano).</summary>
    Failed = 2,
}

/// <summary>
/// Mensagem enviada a um cliente numa ocasiao (#25, base da #17): uma por cliente, ocasiao, ano e canal, para nunca repetir.
/// </summary>
public sealed class ClientMessage : Entity, ITenantOwned
{
    public Guid TenantId { get; private set; }

    private ClientMessage() { } // EF

    public Guid ClientId { get; private set; }
    public MessageOccasion Occasion { get; private set; }
    public int Year { get; private set; }
    public MessageChannel Channel { get; private set; }
    public DateTimeOffset SentAt { get; private set; }
    /// <summary>Nulo = automatico (#17).</summary>
    public Guid? UserId { get; private set; }
    public MessageStatus Status { get; private set; } = MessageStatus.Sent;
    public string? Error { get; private set; }
    public const int ErrorMax = 300;

    public void MarkFailed(string error)
    {
        Status = MessageStatus.Failed;
        Error = error.Length > ErrorMax ? error[..ErrorMax] : error;
    }

    public static ClientMessage Create(Guid clientId, MessageOccasion occasion, int year, MessageChannel channel, DateTimeOffset now, Guid? userId) =>
        new() { ClientId = clientId, Occasion = occasion, Year = year, Channel = channel, SentAt = now, UserId = userId };
}

/// <summary>Aniversarios: proxima ocorrencia, idade e texto da mensagem.</summary>
public static class Birthdays
{
    /// <summary>Aniversario no ano dado (29/02 vira 28/02 em ano nao bissexto).</summary>
    public static DateOnly InYear(DateOnly birth, int year) =>
        new(year, birth.Month, Math.Min(birth.Day, DateTime.DaysInMonth(year, birth.Month)));

    /// <summary>Datas de aniversario dentro do periodo (inclusive), uma por ano coberto.</summary>
    public static IEnumerable<DateOnly> Between(DateOnly birth, DateOnly from, DateOnly to)
    {
        for (var y = from.Year; y <= to.Year; y++)
        {
            var d = InYear(birth, y);
            if (d >= from && d <= to)
            {
                yield return d;
            }
        }
    }

    /// <summary>Escolha estavel por cliente e ano (mesma variacao toda vez que abrir; muda de um ano para o outro).</summary>
    public static int Pick(Guid clientId, int year, int count)
    {
        if (count <= 1)
        {
            return 0;
        }

        var bytes = clientId.ToByteArray();
        var hash = (uint)year * 2654435761u;
        foreach (var b in bytes)
        {
            hash = (hash ^ b) * 16777619u;
        }

        return (int)(hash % (uint)count);
    }

    public static int AgeOn(DateOnly birth, DateOnly day) =>
        day.Year - birth.Year - (day < InYear(birth, day.Year) ? 1 : 0);

    public static string FirstName(string fullName) =>
        fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? Capitalize(first) : fullName.Trim();

    /// <summary>Troca {nome}, {corretora} e {idade} no modelo.</summary>
    public static string Fill(string template, string firstName, string brokerName, int? age) =>
        template.Replace("{nome}", firstName, StringComparison.OrdinalIgnoreCase)
            .Replace("{corretora}", brokerName, StringComparison.OrdinalIgnoreCase)
            .Replace("{idade}", age?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    private static string Capitalize(string s) =>
        s.Length == 0 ? s : char.ToUpper(s[0], System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + s[1..].ToLower(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
}
