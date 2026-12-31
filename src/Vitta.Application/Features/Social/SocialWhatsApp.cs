using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Ai;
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

public sealed record SentMessage(Guid ClientId, int Year, DateTimeOffset SentAt, MessageChannel Channel);

public interface IClientMessageRepository
{
    /// <summary>Clientes com data de nascimento, sem os falecidos (projecao leve, filtrada em memoria pelo periodo).</summary>
    Task<IReadOnlyList<BirthdayClient>> BirthdayClientsAsync(CancellationToken ct = default);
    /// <summary>So as que sairam (as recusadas ficam de fora).</summary>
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
/// <param name="SentChannel">Por onde saiu: WhatsApp (o corretor) ou Email (automatico).</param>
/// <param name="Texts">Todas as variacoes, a escolhida primeiro (botao "Outra mensagem").</param>
public sealed record BirthdayDto(
    Guid ClientId, string Name, string FirstName, string? Phone, DateOnly Date, int Age, bool AcceptsMessages, DateTimeOffset? SentAt, string Text,
    IReadOnlyList<string> Texts, MessageChannel? SentChannel = null);

/// <param name="Message">Modelo atual (com {nome}, {corretora}, {idade}).</param>
/// <param name="PhotosEnabled">Cartao com foto do banco de imagens (chave no servidor e "Usar fotos" ligado).</param>
/// <param name="PhotosAvailable">Banco de imagens configurado: da para escolher a foto, mesmo com "Usar fotos" desligado.</param>
public sealed record WhatsAppAgendaDto(string BrokerName, string Message, bool IsDefaultMessage, IReadOnlyList<BirthdayDto> Birthdays,
    bool PhotosEnabled, bool PhotosAvailable);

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
            .GroupBy(m => (m.ClientId, m.Year)).ToDictionary(g => g.Key, g => g.OrderBy(m => m.Channel).First()); // WhatsApp do corretor vale mais que o e-mail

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
                var done = sent.GetValueOrDefault((c.Id, date.Year));
                list.Add(new BirthdayDto(c.Id, c.FullName, first, WhatsAppPhone.ForLink(c.Phone), date, age, c.AcceptsMessages,
                    done?.SentAt, texts[0], texts, done?.Channel));
            }
        }

        return new WhatsAppAgendaDto(broker, s.EffectiveBirthdayMessage, s.BirthdayMessage is null,
            list.OrderBy(b => b.Date).ThenBy(b => b.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList(),
            stock.IsEnabled && s.UsePhotos, stock.IsEnabled);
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

/// <param name="Text">Mensagem pronta, com o nome do cliente.</param>
/// <param name="Template">A mesma com {nome} e {corretora}: volta em "Avoid" no proximo pedido.</param>
public sealed record BirthdayTextDto(string Text, string Template);

/// <summary>
/// Mensagem de aniversario nova escrita pela IA, so para este envio. O nome do cliente nao vai para a IA: entra aqui,
/// no lugar de {nome}.
/// </summary>
/// <param name="Avoid">Modelos ja mostrados nesta tela, para vir uma mensagem diferente.</param>
public sealed record WriteBirthdayTextCommand(Guid ClientId, string? Instruction, IReadOnlyList<string>? Avoid) : ICommand<Result<BirthdayTextDto>>;

public sealed class WriteBirthdayTextHandler(
    IClientRepository clients, ISocialSettingsRepository settings, SocialBrandService brands, Platform.ModuleGate modules,
    Platform.AiChoiceResolver aiChoice, IAiService ai) : ICommandHandler<WriteBirthdayTextCommand, Result<BirthdayTextDto>>
{
    private const int MaxAvoid = 10;

    public async ValueTask<Result<BirthdayTextDto>> Handle(WriteBirthdayTextCommand c, CancellationToken ct)
    {
        if (await modules.EnsureAsync(Domain.Tenants.TenantModule.SocialAi, ct) is { IsFailure: true } gate)
        {
            return gate.Error;
        }

        if (await clients.GetByIdAsync(c.ClientId, ct) is not { } client)
        {
            return ClientErrors.NotFound(c.ClientId);
        }

        if (!client.AcceptsMessages)
        {
            return Error.Conflict("WhatsApp.OptOut", "Este cliente pediu para não receber mensagens.");
        }

        var s = await settings.GetAsync(ct) ?? SocialSettings.CreateDefault();
        var first = Birthdays.FirstName(client.FullName);
        var instruction = c.Instruction?.Trim() is { Length: > 0 } i ? (i.Length > 500 ? i[..500] : i) : null;
        var avoid = (c.Avoid ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).TakeLast(MaxAvoid / 2)
            .Concat(s.BirthdayMessages).Take(MaxAvoid).Select(a => a.Length > 600 ? a[..600] : a).ToList();

        BirthdayMessageResult written;
        try
        {
            written = await ai.WriteBirthdayMessageAsync(new BirthdayMessageRequest(s.Tone.ToString(), instruction, avoid, await aiChoice.ResolveAsync(ct)), ct);
        }
        catch (AiUnavailableException ex)
        {
            return Error.Validation("Social.AiUnavailable",
                $"A IA não conseguiu escrever a mensagem agora ({ex.Message}). Tente de novo em instantes ou edite o texto.");
        }

        return new BirthdayTextDto(Birthdays.Fill(written.Text, first, (await brands.GetAsync(ct)).Brand.Name, null), written.Text);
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
/// <param name="PhotoRef">Foto escolhida pelo corretor ("pixabay:123"); <see cref="NoPhoto"/> = so a cor da marca; nulo = automatica.</param>
public sealed record GetBirthdayCardQuery(Guid ClientId, int Shuffle = 0, string? PhotoRef = null) : IQuery<Result<byte[]>>
{
    public const string NoPhoto = "none";
}

public sealed class GetBirthdayCardHandler(
    IClientRepository clients, ISocialSettingsRepository settings, SocialBrandService brands, SocialArtService art, BirthdayPhotos photos,
    TimeProvider time) : IQueryHandler<GetBirthdayCardQuery, Result<byte[]>>
{
    private static readonly string[] Subtitles =
    [
        "Muita saúde, alegrias e conquistas no seu novo ano.",
        "Que o seu novo ciclo seja leve e cheio de boas notícias.",
        "Saúde, paz e momentos especiais com quem você ama.",
        "Que não faltem motivos para sorrir neste novo ano.",
    ];

    public async ValueTask<Result<byte[]>> Handle(GetBirthdayCardQuery q, CancellationToken ct)
    {
        if (await clients.GetByIdAsync(q.ClientId, ct) is not { } client)
        {
            return ClientErrors.NotFound(q.ClientId);
        }

        var first = Birthdays.FirstName(client.FullName);
        var year = time.Today().Year;
        byte[]? photo = null;
        if (q.PhotoRef?.Trim() is { Length: > 0 } chosen)
        {
            if (chosen != GetBirthdayCardQuery.NoPhoto)
            {
                // Escolha do corretor: se a foto falhar, avisa (nao troca por um cartao sem foto em silencio).
                try
                {
                    photo = await photos.GetAsync(chosen, ct);
                }
                catch (Exception ex) when (ex is StockPhotoException or HttpRequestException)
                {
                    return SocialErrors.PhotoUnavailable(ex.Message);
                }

                if (photo is null)
                {
                    return SocialErrors.PhotoNotFound;
                }
            }
        }
        else if ((await settings.GetAsync(ct))?.UsePhotos ?? true)
        {
            photo = await photos.PickAsync(Birthdays.Pick(client.Id, year, 1000) + Math.Max(0, q.Shuffle), ct);
        }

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

            return await GetAsync(list[index % list.Count].Ref, ct);
        }
        catch (Exception ex) when (ex is StockPhotoException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Foto de aniversario indisponivel; cartao sai so com a cor da marca.");
            return null;
        }
    }

    /// <summary>Uma foto pelo identificador; nulo = nao existe (ou sem banco de fotos). Lanca <see cref="StockPhotoException"/>.</summary>
    public async Task<byte[]?> GetAsync(string photoRef, CancellationToken ct)
    {
        if (!stock.IsEnabled)
        {
            return null;
        }

        lock (Gate)
        {
            if (Files.TryGetValue(photoRef, out var cached))
            {
                return cached;
            }
        }

        if (await stock.DownloadAsync(photoRef, ct) is not { } file)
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
