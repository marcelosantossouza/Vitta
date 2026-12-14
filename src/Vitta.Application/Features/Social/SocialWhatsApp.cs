using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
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
    /// <summary>Apaga o registro (envio de teste); devolve se havia algum.</summary>
    Task<bool> RemoveAsync(Guid clientId, MessageOccasion occasion, int year, MessageChannel channel, CancellationToken ct = default);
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
/// <param name="Text">Mensagem pronta, com o nome do cliente (a variacao escolhida para ele).</param>
/// <param name="Texts">Todas as variacoes, a escolhida primeiro (botao "Outra mensagem").</param>
public sealed record BirthdayDto(
    Guid ClientId, string Name, string FirstName, string? Phone, DateOnly Date, int Age, bool AcceptsMessages, DateTimeOffset? SentAt, string Text,
    IReadOnlyList<string> Texts);

/// <param name="Message">Modelo atual (com {nome}, {corretora}, {idade}).</param>
/// <param name="PhotosEnabled">Cartao com foto do banco de imagens (chave no servidor e "Usar fotos" ligado).</param>
public sealed record WhatsAppAgendaDto(string BrokerName, string Message, bool IsDefaultMessage, IReadOnlyList<BirthdayDto> Birthdays,
    bool PhotosEnabled);

/// <summary>Aniversariantes do periodo (para o calendario e a lista "para enviar hoje").</summary>
public sealed record GetWhatsAppAgendaQuery(DateOnly From, DateOnly To) : IQuery<Result<WhatsAppAgendaDto>>;

public sealed class GetWhatsAppAgendaHandler(
    IClientMessageRepository messages, ISocialSettingsRepository settings, SocialBrandService brands, IStockPhotoService stock)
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
                var templates = s.BirthdayMessages;
                var pick = Birthdays.Pick(c.Id, date.Year, templates.Count);
                var texts = templates.Skip(pick).Concat(templates.Take(pick)).Select(t => Birthdays.Fill(t, first, broker, age)).ToList();
                list.Add(new BirthdayDto(c.Id, c.FullName, first, WhatsAppPhone.ForLink(c.Phone), date, age, c.AcceptsMessages,
                    sent.TryGetValue((c.Id, date.Year), out var at) ? at : null, texts[0], texts));
            }
        }

        return new WhatsAppAgendaDto(broker, s.EffectiveBirthdayMessage, s.BirthdayMessage is null,
            list.OrderBy(b => b.Date).ThenBy(b => b.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList(),
            stock.IsEnabled && s.UsePhotos);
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

/// <summary>Desfaz o registro do envio (ex.: teste), para o aniversario voltar a aparecer como pendente.</summary>
public sealed record UndoBirthdaySentCommand(Guid ClientId, int Year) : ICommand<Result>;

public sealed class UndoBirthdaySentHandler(
    IClientMessageRepository messages, IContactLogRepository logs, IUserRepository users, ICurrentUser user, TimeProvider time,
    IUnitOfWork uow) : ICommandHandler<UndoBirthdaySentCommand, Result>
{
    public async ValueTask<Result> Handle(UndoBirthdaySentCommand c, CancellationToken ct)
    {
        if (!await messages.RemoveAsync(c.ClientId, MessageOccasion.Birthday, c.Year, MessageChannel.WhatsApp, ct))
        {
            return Result.Success();
        }

        var name = user.UserId is { } uid ? (await users.GetByIdAsync(uid, ct))?.Name : null;
        var log = ContactLog.Create(null, c.ClientId, time.GetUtcNow(), ContactChannel.WhatsApp,
            $"Registro do envio de aniversário de {c.Year} desfeito.", user.UserId, name);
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
/// <param name="Shuffle">0 = a foto escolhida para o cliente; 1, 2... = "Outra foto".</param>
public sealed record GetBirthdayCardQuery(Guid ClientId, int Shuffle = 0) : IQuery<byte[]?>;

public sealed class GetBirthdayCardHandler(
    IClientRepository clients, ISocialSettingsRepository settings, SocialBrandService brands, SocialArtService art, BirthdayPhotos photos,
    TimeProvider time) : IQueryHandler<GetBirthdayCardQuery, byte[]?>
{
    private static readonly string[] Subtitles =
    [
        "Muita saúde, alegrias e conquistas no seu novo ano.",
        "Que o seu novo ciclo seja leve e cheio de boas notícias.",
        "Saúde, paz e momentos especiais com quem você ama.",
        "Que não faltem motivos para sorrir neste novo ano.",
    ];

    public async ValueTask<byte[]?> Handle(GetBirthdayCardQuery q, CancellationToken ct)
    {
        if (await clients.GetByIdAsync(q.ClientId, ct) is not { } client)
        {
            return null;
        }

        var first = Birthdays.FirstName(client.FullName);
        var year = time.Today().Year;
        var usePhotos = (await settings.GetAsync(ct))?.UsePhotos ?? true;
        var photo = usePhotos ? await photos.PickAsync(Birthdays.Pick(client.Id, year, 1000) + Math.Max(0, q.Shuffle), ct) : null;
        return art.Render($"Feliz aniversário, {first}!", Subtitles[Birthdays.Pick(client.Id, year, Subtitles.Length)], "Aniversário",
            await brands.GetAsync(ct), PostArtVariant.Feed, photo);
    }
}

/// <summary>
/// Fotos de aniversario do banco de imagens (Pixabay/Pexels) para o cartao. A busca fica guardada algumas horas
/// (todas as corretoras usam a mesma), para nao gastar a cota do banco de fotos a cada cartao.
/// </summary>
public sealed class BirthdayPhotos(IStockPhotoService stock, TimeProvider time, ILogger<BirthdayPhotos> logger)
{
    // Sem pessoas (bolo, velas): combina com qualquer idade e nao confunde quem aparece na foto com o cliente.
    public const string Query = "birthday cake candles";
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(6);
    private static readonly object Gate = new();
    private const int MaxCachedFiles = 24;
    private static (string? Provider, DateTimeOffset At, IReadOnlyList<StockPhoto> Photos) cache;
    private static readonly Dictionary<string, byte[]> Files = new(StringComparer.Ordinal);
    private static readonly Queue<string> FileOrder = new();

    /// <summary>Foto numero <paramref name="index"/> (com volta) ou nulo sem banco de fotos ou se falhar.</summary>
    public async Task<byte[]?> PickAsync(int index, CancellationToken ct)
    {
        if (!stock.IsEnabled)
        {
            return null;
        }

        try
        {
            var list = await ListAsync(ct);
            if (list.Count == 0)
            {
                return null;
            }

            var photoRef = list[index % list.Count].Ref;
            lock (Gate)
            {
                if (Files.TryGetValue(photoRef, out var cached))
                {
                    return cached;
                }
            }

            var file = await stock.DownloadAsync(photoRef, ct);
            if (file is null)
            {
                return null;
            }

            lock (Gate)
            {
                if (Files.TryAdd(photoRef, file.Data))
                {
                    FileOrder.Enqueue(photoRef);
                    while (FileOrder.Count > MaxCachedFiles)
                    {
                        Files.Remove(FileOrder.Dequeue());
                    }
                }
            }

            return file.Data;
        }
        catch (Exception ex) when (ex is StockPhotoException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Foto de aniversario indisponivel; cartao sai so com a cor da marca.");
            return null;
        }
    }

    private async Task<IReadOnlyList<StockPhoto>> ListAsync(CancellationToken ct)
    {
        lock (Gate)
        {
            if (cache.Provider == stock.ProviderName && cache.Photos is { Count: > 0 } && time.GetUtcNow() - cache.At < CacheFor)
            {
                return cache.Photos;
            }
        }

        var photos = await stock.SearchAsync(Query, 1, 30, null, ct);
        if (photos.Count > 0)
        {
            lock (Gate)
            {
                cache = (stock.ProviderName, time.GetUtcNow(), photos);
            }
        }

        return photos;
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
