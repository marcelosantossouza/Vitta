using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Common;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Social;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Social;

// Agenda do Vitta no Google Agenda ou no iPhone (#26): um endereco .ics secreto por usuario, so leitura. O programa de
// agenda busca o arquivo de tempos em tempos; nao ha login no Google nem gravacao na agenda da pessoa.

public interface ICalendarFeedRepository
{
    /// <summary>Dono do codigo, em qualquer corretora (o pedido chega sem login).</summary>
    Task<User?> FindUserAsync(string token, CancellationToken ct = default);
}

/// <param name="Path">Caminho do arquivo no proprio site; nulo = agenda desligada.</param>
public sealed record CalendarLinkDto(string? Path)
{
    public static CalendarLinkDto For(User user) => new(user.CalendarToken is { } t ? $"/api/public/calendar/{t}.ics" : null);
}

public sealed record GetCalendarLinkQuery : IQuery<Result<CalendarLinkDto>>;

public sealed class GetCalendarLinkHandler(ICurrentUser current, IUserRepository users) : IQueryHandler<GetCalendarLinkQuery, Result<CalendarLinkDto>>
{
    public async ValueTask<Result<CalendarLinkDto>> Handle(GetCalendarLinkQuery q, CancellationToken ct) =>
        current.UserId is { } id && await users.GetByIdAsync(id, ct) is { } user ? CalendarLinkDto.For(user) : UserErrors.NotFound(Guid.Empty);
}

/// <summary>Cria o endereco (ou troca: o anterior para de funcionar) ou desliga a agenda.</summary>
public sealed record SetCalendarLinkCommand(bool Enabled) : ICommand<Result<CalendarLinkDto>>;

public sealed class SetCalendarLinkHandler(ICurrentUser current, IUserRepository users, IUnitOfWork uow)
    : ICommandHandler<SetCalendarLinkCommand, Result<CalendarLinkDto>>
{
    public async ValueTask<Result<CalendarLinkDto>> Handle(SetCalendarLinkCommand c, CancellationToken ct)
    {
        // Equipe da Vitta em modo suporte nao e usuario da corretora: nao cria endereco permanente para os dados dela.
        if (current.UserId is not { } id || await users.GetByIdAsync(id, ct) is not { } user)
        {
            return UserErrors.NotFound(Guid.Empty);
        }

        user.SetCalendarToken(c.Enabled ? Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(24)) : null);
        await uow.SaveChangesAsync(ct);
        return CalendarLinkDto.For(user);
    }
}

/// <summary>O arquivo .ics. Nulo = codigo invalido, usuario desativado ou corretora suspensa.</summary>
public sealed record GetCalendarFeedQuery(string Token) : IQuery<string?>;

public sealed class GetCalendarFeedHandler(
    ICalendarFeedRepository feeds, ITenantContext tenant, ITenantRepository tenants, IClientMessageRepository messages, ISocialPostRepository posts,
    SocialOptions options, TimeProvider time) : IQueryHandler<GetCalendarFeedQuery, string?>
{
    private const int DaysBack = 30;
    private const int DaysAhead = 400; // sempre cobre o proximo aniversario de todo cliente

    public async ValueTask<string?> Handle(GetCalendarFeedQuery q, CancellationToken ct)
    {
        if (q.Token.Length != 32 || await feeds.FindUserAsync(q.Token, ct) is not { IsActive: true, TenantId: { } tenantId }
            || await tenants.GetByIdAsync(tenantId, ct) is not { } broker || broker.Status == TenantStatus.Suspended)
        {
            return null;
        }

        tenant.Use(tenantId);
        var today = time.Today();
        var (from, to) = (today.AddDays(-DaysBack), today.AddDays(DaysAhead));
        var site = options.PublicBaseUrl?.TrimEnd('/');
        var ics = new IcsWriter($"Vitta · {broker.Name}", time.GetUtcNow());

        // So o primeiro nome e a idade: o conteudo vai para o Google. Quem pediu para nao receber mensagens fica de fora.
        foreach (var c in (await messages.BirthdayClientsAsync(ct)).Where(c => c.AcceptsMessages))
        {
            foreach (var date in Birthdays.Between(c.BirthDate, from, to))
            {
                ics.AllDay($"birthday-{c.Id:N}-{date.Year}", date, $"🎂 {Birthdays.FirstName(c.FullName)} faz {Birthdays.AgeOn(c.BirthDate, date)} anos",
                    "Mande os parabéns pelo Vitta.", site is null ? null : $"{site}/clientes/{c.Id}");
            }
        }

        foreach (var d in SpecialDates.Between(from, to))
        {
            ics.AllDay($"date-{d.Date:yyyyMMdd}", d.Date, d.Label, "Data especial: boa hora para um post.", site is null ? null : $"{site}/redes");
        }

        foreach (var p in (await posts.ListAsync(AppClock.BrazilToUtc(from, TimeOnly.MinValue), AppClock.BrazilToUtc(to, TimeOnly.MinValue), ct))
            .Where(p => p.CanShare && p.Channels.Contains(SocialChannel.WhatsApp)))
        {
            ics.Timed($"post-{p.Id:N}", p.ScheduledFor, TimeSpan.FromMinutes(15), $"Enviar no WhatsApp: {p.Headline}", "Post aprovado no Vitta.",
                site is null ? null : $"{site}/redes");
        }

        return ics.ToString();
    }
}

/// <summary>Arquivo iCalendar (RFC 5545): linhas com CRLF, texto escapado e quebra a cada 75 bytes.</summary>
public sealed class IcsWriter
{
    private readonly StringBuilder _sb = new();
    private readonly string _stamp;

    public IcsWriter(string name, DateTimeOffset now)
    {
        _stamp = Utc(now);
        Line("BEGIN:VCALENDAR");
        Line("VERSION:2.0");
        Line("PRODID:-//Vitta//Agenda//PT-BR");
        Line("CALSCALE:GREGORIAN");
        Line("METHOD:PUBLISH");
        Line("X-WR-CALNAME:" + Escape(name));
        Line("X-WR-TIMEZONE:America/Sao_Paulo");
        Line("REFRESH-INTERVAL;VALUE=DURATION:PT6H");
        Line("X-PUBLISHED-TTL:PT6H");
    }

    public void AllDay(string uid, DateOnly date, string title, string description, string? url)
    {
        Begin(uid, title, description, url);
        Line("DTSTART;VALUE=DATE:" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Line("DTEND;VALUE=DATE:" + date.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Line("TRANSP:TRANSPARENT"); // nao marca a pessoa como ocupada
        Line("END:VEVENT");
    }

    public void Timed(string uid, DateTimeOffset start, TimeSpan duration, string title, string description, string? url)
    {
        Begin(uid, title, description, url);
        Line("DTSTART:" + Utc(start));
        Line("DTEND:" + Utc(start + duration));
        Line("TRANSP:TRANSPARENT");
        Line("END:VEVENT");
    }

    public override string ToString() => _sb + "END:VCALENDAR\r\n";

    public static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
            .ReplaceLineEndings("\\n");

    private void Begin(string uid, string title, string description, string? url)
    {
        Line("BEGIN:VEVENT");
        Line($"UID:{uid}@vitta");
        Line("DTSTAMP:" + _stamp);
        Line("SUMMARY:" + Escape(title));
        Line("DESCRIPTION:" + Escape(url is null ? description : $"{description}\n{url}"));
        if (url is not null)
        {
            Line("URL:" + url);
        }
    }

    private static string Utc(DateTimeOffset at) => at.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Dobra em 75 bytes sem partir um caractere ao meio (acento, emoji).</summary>
    private void Line(string line)
    {
        var bytes = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > 75)
            {
                _sb.Append("\r\n ");
                bytes = 1;
            }

            _sb.Append(rune);
            bytes += rune.Utf8SequenceLength;
        }

        _sb.Append("\r\n");
    }
}
