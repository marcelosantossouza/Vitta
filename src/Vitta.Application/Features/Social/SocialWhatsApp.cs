using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Common;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Contacts;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

// WhatsApp do proprio corretor (#25): sem API paga. O Vitta prepara imagem e texto, o corretor envia com um toque
// (compartilhar do celular ou wa.me) e o Vitta registra para lembrar e nunca repetir.

public sealed record BirthdayClient(Guid Id, string FullName, string? Phone, DateOnly BirthDate, bool AcceptsMessages);

public sealed record SentMessage(Guid ClientId, int Year, DateTimeOffset SentAt);

public interface IClientMessageRepository
{
    /// <summary>Clientes com data de nascimento (projecao leve, filtrada em memoria pelo periodo).</summary>
    Task<IReadOnlyList<BirthdayClient>> BirthdayClientsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SentMessage>> SentAsync(MessageOccasion occasion, IReadOnlyCollection<int> years, CancellationToken ct = default);
    Task<bool> ExistsAsync(Guid clientId, MessageOccasion occasion, int year, MessageChannel channel, CancellationToken ct = default);
    void Add(ClientMessage message);
}

public static class WhatsAppPhone
{
    /// <summary>Numero para wa.me (so digitos com o 55). Nulo = sem celular valido.</summary>
    public static string? ForLink(string? phone)
    {
        var d = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        return d.Length switch
        {
            10 or 11 => "55" + d,
            12 or 13 when d.StartsWith("55", StringComparison.Ordinal) => d,
            _ => null,
        };
    }
}

/// <param name="Phone">Para wa.me (55 + DDD + numero); nulo = sem celular.</param>
/// <param name="Text">Mensagem pronta, com o nome do cliente.</param>
public sealed record BirthdayDto(
    Guid ClientId, string Name, string FirstName, string? Phone, DateOnly Date, int Age, bool AcceptsMessages, DateTimeOffset? SentAt, string Text);

/// <param name="Message">Modelo atual (com {nome}, {corretora}, {idade}).</param>
public sealed record WhatsAppAgendaDto(string BrokerName, string Message, bool IsDefaultMessage, IReadOnlyList<BirthdayDto> Birthdays);

/// <summary>Aniversariantes do periodo (para o calendario e a lista "para enviar hoje").</summary>
public sealed record GetWhatsAppAgendaQuery(DateOnly From, DateOnly To) : IQuery<Result<WhatsAppAgendaDto>>;

public sealed class GetWhatsAppAgendaHandler(IClientMessageRepository messages, ISocialSettingsRepository settings, SocialBrandService brands)
    : IQueryHandler<GetWhatsAppAgendaQuery, Result<WhatsAppAgendaDto>>
{
    public async ValueTask<Result<WhatsAppAgendaDto>> Handle(GetWhatsAppAgendaQuery q, CancellationToken ct)
    {
        if (q.To < q.From || q.To.DayNumber - q.From.DayNumber > 100)
        {
            return Error.Validation("WhatsApp.Period", "Escolha um período de até 100 dias.");
        }

        var s = await settings.GetAsync(ct) ?? SocialSettings.CreateDefault();
        var broker = (await brands.GetAsync(ct)).Brand.Name;
        var years = Enumerable.Range(q.From.Year, q.To.Year - q.From.Year + 1).ToList();
        var sent = (await messages.SentAsync(MessageOccasion.Birthday, years, ct))
            .GroupBy(m => (m.ClientId, m.Year)).ToDictionary(g => g.Key, g => g.Max(m => m.SentAt));

        var list = new List<BirthdayDto>();
        foreach (var c in await messages.BirthdayClientsAsync(ct))
        {
            foreach (var date in Birthdays.Between(c.BirthDate, q.From, q.To))
            {
                var first = Birthdays.FirstName(c.FullName);
                var age = Birthdays.AgeOn(c.BirthDate, date);
                list.Add(new BirthdayDto(c.Id, c.FullName, first, WhatsAppPhone.ForLink(c.Phone), date, age, c.AcceptsMessages,
                    sent.TryGetValue((c.Id, date.Year), out var at) ? at : null, Birthdays.Fill(s.EffectiveBirthdayMessage, first, broker, age)));
            }
        }

        return new WhatsAppAgendaDto(broker, s.EffectiveBirthdayMessage, s.BirthdayMessage is null,
            list.OrderBy(b => b.Date).ThenBy(b => b.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList());
    }
}

/// <summary>O corretor mandou a mensagem de aniversario pelo WhatsApp: registra (uma por ano) e anota no historico do cliente.</summary>
public sealed record MarkBirthdaySentCommand(Guid ClientId, int Year) : ICommand<Result>;

public sealed class MarkBirthdaySentHandler(
    IClientRepository clients, IClientMessageRepository messages, IContactLogRepository logs, IUserRepository users,
    ICurrentUser user, TimeProvider time, IUnitOfWork uow) : ICommandHandler<MarkBirthdaySentCommand, Result>
{
    public async ValueTask<Result> Handle(MarkBirthdaySentCommand c, CancellationToken ct)
    {
        if (await clients.GetByIdAsync(c.ClientId, ct) is not { } client)
        {
            return ClientErrors.NotFound(c.ClientId);
        }

        if (!client.AcceptsMessages)
        {
            return Error.Conflict("WhatsApp.OptOut", "Este cliente pediu para não receber mensagens.");
        }

        if (c.Year < 2000 || c.Year > time.Today().Year + 1)
        {
            return Error.Validation("WhatsApp.Year", "Ano inválido.");
        }

        if (await messages.ExistsAsync(client.Id, MessageOccasion.Birthday, c.Year, MessageChannel.WhatsApp, ct))
        {
            return Result.Success(); // ja registrado: nao duplica
        }

        var now = time.GetUtcNow();
        messages.Add(ClientMessage.Create(client.Id, MessageOccasion.Birthday, c.Year, MessageChannel.WhatsApp, now, user.UserId));
        var name = user.UserId is { } uid ? (await users.GetByIdAsync(uid, ct))?.Name : null;
        var log = ContactLog.Create(null, client.Id, now, ContactChannel.WhatsApp, $"Mensagem de aniversário de {c.Year} enviada pelo WhatsApp.", user.UserId, name);
        if (log.IsSuccess)
        {
            logs.Add(log.Value);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>LGPD: o cliente aceita (ou nao) receber mensagens de aniversario e datas especiais.</summary>
public sealed record SetClientMessagesCommand(Guid ClientId, bool Accepts) : ICommand<Result>;

public sealed class SetClientMessagesHandler(IClientRepository clients, IUnitOfWork uow) : ICommandHandler<SetClientMessagesCommand, Result>
{
    public async ValueTask<Result> Handle(SetClientMessagesCommand c, CancellationToken ct)
    {
        if (await clients.GetByIdAsync(c.ClientId, ct) is not { } client)
        {
            return ClientErrors.NotFound(c.ClientId);
        }

        client.SetAcceptsMessages(c.Accepts);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Modelo da mensagem de aniversario da corretora (vazio = volta ao padrao).</summary>
public sealed record SaveBirthdayMessageCommand(string? Message) : ICommand<Result>;

public sealed class SaveBirthdayMessageHandler(ISocialSettingsRepository settings, IUnitOfWork uow) : ICommandHandler<SaveBirthdayMessageCommand, Result>
{
    public async ValueTask<Result> Handle(SaveBirthdayMessageCommand c, CancellationToken ct)
    {
        var s = await settings.GetAsync(ct);
        if (s is null)
        {
            s = SocialSettings.CreateDefault();
            settings.Add(s);
        }

        var result = s.SetBirthdayMessage(c.Message);
        if (result.IsSuccess)
        {
            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}

/// <summary>Cartao de aniversario com a cor e o logo da corretora (PNG quadrado, bom para o WhatsApp).</summary>
public sealed record GetBirthdayCardQuery(Guid ClientId) : IQuery<byte[]?>;

public sealed class GetBirthdayCardHandler(IClientRepository clients, SocialBrandService brands, SocialArtService art)
    : IQueryHandler<GetBirthdayCardQuery, byte[]?>
{
    public async ValueTask<byte[]?> Handle(GetBirthdayCardQuery q, CancellationToken ct)
    {
        if (await clients.GetByIdAsync(q.ClientId, ct) is not { } client)
        {
            return null;
        }

        var first = Birthdays.FirstName(client.FullName);
        return art.Render($"Feliz aniversário, {first}!", "Muita saúde, alegrias e conquistas no seu novo ano.", "Aniversário",
            await brands.GetAsync(ct), PostArtVariant.Feed);
    }
}

/// <summary>O corretor mandou o post pelo proprio WhatsApp: marca o canal como enviado.</summary>
public sealed record MarkPostWhatsAppSentCommand(Guid PostId) : ICommand<Result>;

public sealed class MarkPostWhatsAppSentHandler(ISocialPostRepository posts, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<MarkPostWhatsAppSentCommand, Result>
{
    public async ValueTask<Result> Handle(MarkPostWhatsAppSentCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.PostId, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        var result = post.MarkWhatsAppSent(time.GetUtcNow());
        if (result.IsSuccess)
        {
            await uow.SaveChangesAsync(ct);
        }

        return result;
    }
}
