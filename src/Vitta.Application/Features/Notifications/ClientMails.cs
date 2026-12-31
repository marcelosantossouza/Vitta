using System.Globalization;
using System.Net;
using System.Net.Mail;
using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Common;
using Vitta.Application.Features.Platform;
using Vitta.Application.Features.Social;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Contacts;
using Vitta.Domain.Settings;
using Vitta.Domain.Social;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Notifications;

// E-mails automaticos para os clientes (#17): aniversario, Natal e Ano Novo, pelo servidor de e-mail da Vitta e em nome da
// corretora. Uma mensagem por cliente, ocasiao e ano, somando os canais: quem ja recebeu pelo WhatsApp nao recebe o e-mail.

public sealed record MailClient(Guid Id, string FullName, string Email, DateOnly? BirthDate);

public sealed record MailFailureDto(Guid ClientId, string Name, string? Email, DateTimeOffset At);

public interface IClientMailRepository
{
    Task<ClientMailSettings?> GetSettingsAsync(CancellationToken ct = default);
    void Add(ClientMailSettings settings);
    /// <summary>Clientes com e-mail que aceitam mensagens, sem os falecidos.</summary>
    Task<IReadOnlyList<MailClient>> ReachableAsync(CancellationToken ct = default);
    /// <summary>Quem ja teve mensagem da ocasiao no ano, por qualquer canal (inclusive e-mail recusado).</summary>
    Task<IReadOnlySet<Guid>> HandledAsync(MessageOccasion occasion, int year, CancellationToken ct = default);
    /// <summary>E-mails a clientes de todas as corretoras: o servidor de e-mail e um so.</summary>
    Task<int> CountAllTenantsSinceAsync(DateTimeOffset since, CancellationToken ct = default);
    Task<int> CountSentSinceAsync(DateTimeOffset since, CancellationToken ct = default);
    Task<int> CountClientsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<MailFailureDto>> FailuresSinceAsync(DateTimeOffset since, CancellationToken ct = default);
    /// <summary>Mensagem de e-mail de qualquer corretora (o descadastro chega sem login).</summary>
    Task<ClientMessage?> FindInAnyTenantAsync(Guid id, CancellationToken ct = default);
    void Add(ClientMessage message);
    void Remove(ClientMessage message);
}

// ---------- Configuracao ----------

/// <param name="Ready">Servidor de e-mail e endereco publico configurados; sem eles nada sai.</param>
/// <param name="BirthdayMessage">Texto do aniversario (o mesmo do WhatsApp; nulo = os textos do Vitta, que variam).</param>
/// <param name="ClientsWithEmail">Clientes que podem receber: com e-mail valido e que nao pediram para sair.</param>
public sealed record ClientMailSettingsDto(
    bool BirthdayEnabled, bool ChristmasEnabled, bool NewYearEnabled, string ChristmasMessage, string NewYearMessage, string? BirthdayMessage,
    string SendAt, bool Ready, int Clients, int ClientsWithEmail, int SentLast30Days, IReadOnlyList<MailFailureDto> Failures);

public sealed record GetClientMailSettingsQuery : IQuery<ClientMailSettingsDto>;

public sealed class GetClientMailSettingsHandler(
    IClientMailRepository mails, ISocialSettingsRepository social, IEmailSender email, SocialOptions options, TimeProvider time)
    : IQueryHandler<GetClientMailSettingsQuery, ClientMailSettingsDto>
{
    public async ValueTask<ClientMailSettingsDto> Handle(GetClientMailSettingsQuery q, CancellationToken ct)
    {
        var s = await mails.GetSettingsAsync(ct) ?? ClientMailSettings.CreateDefault();
        var since = time.GetUtcNow().AddDays(-30);
        return new ClientMailSettingsDto(s.BirthdayEnabled, s.ChristmasEnabled, s.NewYearEnabled,
            s.ChristmasMessage ?? ClientMailSettings.DefaultChristmasMessage, s.NewYearMessage ?? ClientMailSettings.DefaultNewYearMessage,
            (await social.GetAsync(ct))?.BirthdayMessage, s.SendAt.ToString("HH:mm", CultureInfo.InvariantCulture),
            email.IsConfigured && ClientMail.BaseUrl(options, email) is not null, await mails.CountClientsAsync(ct),
            (await mails.ReachableAsync(ct)).Count(c => ClientMail.IsAddress(c.Email)), await mails.CountSentSinceAsync(since, ct),
            await mails.FailuresSinceAsync(since, ct));
    }
}

public sealed record UpdateClientMailSettingsCommand(
    bool BirthdayEnabled, bool ChristmasEnabled, bool NewYearEnabled, string? ChristmasMessage, string? NewYearMessage, string SendAt) : ICommand<Result>;

public sealed class UpdateClientMailSettingsHandler(IClientMailRepository mails, IUnitOfWork uow) : ICommandHandler<UpdateClientMailSettingsCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateClientMailSettingsCommand c, CancellationToken ct)
    {
        if (!TimeOnly.TryParseExact(c.SendAt ?? string.Empty, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var sendAt))
        {
            return Error.Validation("ClientMail.SendAt", "Horário inválido. Use HH:mm (ex.: 09:00).");
        }

        var current = await mails.GetSettingsAsync(ct);
        var target = current ?? ClientMailSettings.CreateDefault();
        var result = target.Update(c.BirthdayEnabled, c.ChristmasEnabled, c.NewYearEnabled, c.ChristmasMessage, c.NewYearMessage, sendAt);
        if (result.IsFailure)
        {
            return result;
        }

        if (current is null)
        {
            mails.Add(target);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Manda um exemplo so para quem pediu, com a mensagem salva. Nao registra nada.</summary>
public sealed record SendClientMailTestCommand(MessageOccasion Occasion) : ICommand<Result<string>>;

public sealed class SendClientMailTestHandler(
    ClientMailComposer composer, IEmailSender email, ICurrentUser current, IUserRepository users, TimeProvider time)
    : ICommandHandler<SendClientMailTestCommand, Result<string>>
{
    public async ValueTask<Result<string>> Handle(SendClientMailTestCommand c, CancellationToken ct)
    {
        if (!Enum.IsDefined(c.Occasion))
        {
            return Error.Validation("ClientMail.Occasion", "Ocasião inválida.");
        }

        if (!email.IsConfigured)
        {
            return NotificationSettingsErrors.EmailNotConfigured;
        }

        if (current.UserId is not { } id || await users.GetByIdAsync(id, ct) is not { } user)
        {
            return UserErrors.NotFound(Guid.Empty);
        }

        var today = time.Today();
        var sample = new MailClient(user.Id, user.Name, user.Email, today.AddYears(-40));
        var message = (await composer.LoadAsync(ct)).Build(sample, c.Occasion, today, null);
        try
        {
            await email.SendAsync(message with { Subject = "[Teste] " + message.Subject }, ct);
        }
        catch (EmailSendException ex)
        {
            return Error.Validation("ClientMail.SendFailed", $"O servidor de e-mail recusou o envio: {ex.Message}");
        }

        return user.Email;
    }
}

// ---------- Mensagem ----------

public static class ClientMail
{
    /// <summary>Envios por corretora a cada minuto: devagar, para o servidor de e-mail nao tratar como spam.</summary>
    public const int BatchSize = 10;

    /// <summary>Limite por dia somando todas as corretoras; o restante das contas de e-mail fica para resumos e avisos.</summary>
    public const int DailyLimit = 400;

    /// <summary>Recusas seguidas que indicam problema do servidor, e nao dos enderecos.</summary>
    public const int MaxRejectionsInARow = 3;

    public static string? BaseUrl(SocialOptions options, IEmailSender email) =>
        new[] { options.PublicBaseUrl, email.AppUrl }.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))?.TrimEnd('/');

    public static string UnsubscribeUrl(string baseUrl, Guid messageId) => $"{baseUrl}/api/public/mensagens/{PublicPostLink.Code(messageId)}/sair";

    public static bool IsAddress(string? value) =>
        value is not null && MailAddress.TryCreate(value.Trim(), out var a) && a.Address == value.Trim() && a.Host.Contains('.');

    public static string Label(MessageOccasion occasion) => occasion switch
    {
        MessageOccasion.Christmas => "Natal",
        MessageOccasion.NewYear => "Ano Novo",
        _ => "aniversário",
    };
}

/// <summary>Junta uma vez o que e igual para todos os clientes (marca, textos, resposta).</summary>
public sealed class ClientMailComposer(
    IClientMailRepository mails, ISocialSettingsRepository social, INotificationSettingsRepository notifications, SocialBrandService brands)
{
    public async Task<ClientMailTemplate> LoadAsync(CancellationToken ct) =>
        new((await brands.GetAsync(ct)).Brand, await social.GetAsync(ct) ?? SocialSettings.CreateDefault(),
            await mails.GetSettingsAsync(ct) ?? ClientMailSettings.CreateDefault(), (await notifications.GetAsync(ct))?.ReplyTo);
}

public sealed class ClientMailTemplate(SocialBrand brand, SocialSettings social, ClientMailSettings settings, string? replyTo)
{
    /// <param name="unsubscribeUrl">Nulo so no teste.</param>
    public EmailMessage Build(MailClient client, MessageOccasion occasion, DateOnly today, string? unsubscribeUrl)
    {
        var first = Birthdays.FirstName(client.FullName);
        var template = occasion switch
        {
            MessageOccasion.Christmas => settings.ChristmasMessage ?? ClientMailSettings.DefaultChristmasMessage,
            MessageOccasion.NewYear => settings.NewYearMessage ?? ClientMailSettings.DefaultNewYearMessage,
            _ => social.BirthdayMessages[Birthdays.Pick(client.Id, today.Year, social.BirthdayMessages.Count)],
        };
        var subject = occasion switch
        {
            MessageOccasion.Christmas => $"Feliz Natal, {first}!",
            MessageOccasion.NewYear => $"Feliz Ano Novo, {first}!",
            _ => $"Feliz aniversário, {first}!",
        };
        var body = Birthdays.Fill(template, first, brand.Name, client.BirthDate is { } b ? Birthdays.AgeOn(b, today) : null);
        var footer = SocialText.SusepFooter(brand);
        const string why = "Você recebe este e-mail porque é cliente da corretora.";
        var text = $"{body}\n\n--\n{footer}\n{why}" + (unsubscribeUrl is null ? string.Empty : $"\nNão quer mais receber? {unsubscribeUrl}");

        static string H(string s) => WebUtility.HtmlEncode(s);
        var paragraphs = string.Concat(body.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => $"<p style=\"margin:0 0 16px\">{H(p).Replace("\n", "<br>")}</p>"));
        var leave = unsubscribeUrl is null ? string.Empty : $"<br><a href=\"{H(unsubscribeUrl)}\" style=\"color:#5b6b66\">Não quero mais receber mensagens</a>";
        var html = $"""
            <!DOCTYPE html>
            <html lang="pt-BR"><body style="margin:0;padding:24px 12px;background:#f2f5f4;font-family:Arial,Helvetica,sans-serif;color:#16211e">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;background:#ffffff;border-radius:12px;border-top:6px solid {H(brand.AccentColor)}">
            <tr><td style="padding:28px 28px 12px;font-size:18px;line-height:1.55">
            <h1 style="margin:0 0 18px;font-size:24px;line-height:1.25">{H(subject)}</h1>
            {paragraphs}
            </td></tr>
            <tr><td style="padding:14px 28px 24px;font-size:13px;line-height:1.5;color:#5b6b66;border-top:1px solid #e3e9e7">{H(footer)}<br>{why}{leave}</td></tr>
            </table></td></tr></table></body></html>
            """;
        return new EmailMessage([client.Email.Trim()], subject, html, text, replyTo, brand.Name, unsubscribeUrl);
    }
}

// ---------- Envio automatico ----------

/// <summary>Uma rodada do agendador para a corretora atual; devolve quantos sairam. Falha = problema no servidor de e-mail.</summary>
public sealed record SendDueClientMailsCommand : ICommand<Result<int>>;

public sealed class SendDueClientMailsHandler(
    IClientMailRepository mails, ClientMailComposer composer, IContactLogRepository logs, IEmailSender email, BillingGate billing, SocialOptions options,
    IUnitOfWork uow, TimeProvider time, ILogger<SendDueClientMailsHandler> logger) : ICommandHandler<SendDueClientMailsCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(SendDueClientMailsCommand c, CancellationToken ct)
    {
        var due = (await mails.GetSettingsAsync(ct))?.DueAt(time.LocalNow()) ?? [];
        if (due.Count == 0 || !email.IsConfigured || ClientMail.BaseUrl(options, email) is not { } baseUrl
            || (await billing.EnsureWritableAsync(ct)).IsFailure)
        {
            return 0;
        }

        var today = time.Today();
        var midnight = AppClock.BrazilToUtc(today, TimeOnly.MinValue);
        var room = Math.Min(ClientMail.BatchSize, ClientMail.DailyLimit - await mails.CountAllTenantsSinceAsync(midnight, ct));
        if (room <= 0)
        {
            return 0;
        }

        var clients = (await mails.ReachableAsync(ct)).Where(x => ClientMail.IsAddress(x.Email)).ToList();
        var born = clients.Where(x => x.BirthDate is { } b && Birthdays.InYear(b, today.Year) == today).ToList();
        ClientMailTemplate? template = null;
        var (sent, rejections) = (0, 0);
        foreach (var (occasion, year) in due)
        {
            // No proprio aniversario a pessoa recebe so os parabens, e nao dois e-mails.
            var target = occasion == MessageOccasion.Birthday ? born : clients.Except(born).ToList();
            if (target.Count == 0)
            {
                continue;
            }

            var handled = await mails.HandledAsync(occasion, year, ct);
            foreach (var client in target.Where(x => !handled.Contains(x.Id)).Take(room))
            {
                room--;
                template ??= await composer.LoadAsync(ct);

                // Registra antes de mandar: se o sistema cair no meio, ninguem recebe duas vezes.
                var message = ClientMessage.Create(client.Id, occasion, year, MessageChannel.Email, time.GetUtcNow(), null);
                mails.Add(message);
                await uow.SaveChangesAsync(ct);
                try
                {
                    await email.SendAsync(template.Build(client, occasion, today, ClientMail.UnsubscribeUrl(baseUrl, message.Id)), ct);
                }
                catch (EmailSendException ex) when (ex.RecipientRejected)
                {
                    message.MarkFailed(ex.Message);
                    await uow.SaveChangesAsync(ct);
                    if (++rejections >= ClientMail.MaxRejectionsInARow)
                    {
                        return Error.Validation("ClientMail.Rejected", $"O servidor de e-mail recusou {rejections} endereços seguidos: {ex.Message}");
                    }

                    continue;
                }
                catch (EmailSendException ex)
                {
                    mails.Remove(message); // nao saiu: tenta de novo depois
                    await uow.SaveChangesAsync(ct);
                    return Error.Validation("ClientMail.SendFailed", $"O servidor de e-mail recusou o envio: {ex.Message}");
                }

                rejections = 0;
                sent++;
                if (ContactLog.Create(null, client.Id, time.GetUtcNow(), ContactChannel.Email,
                    $"Mensagem de {ClientMail.Label(occasion)} de {year} enviada por e-mail.", null, "Vitta (automático)") is { IsSuccess: true } log)
                {
                    logs.Add(log.Value);
                    await uow.SaveChangesAsync(ct);
                }
            }
        }

        if (sent > 0)
        {
            logger.LogInformation("E-mails a clientes: {Count} enviado(s)", sent);
        }

        return sent;
    }
}

// ---------- Descadastro ----------

public sealed record UnsubscribeDto(string BrokerName, string AccentColor, bool Done);

/// <summary>Link do rodape. Abrir so mostra o botao (antivirus e provedores abrem links sozinhos); confirmar e que descadastra.</summary>
public sealed record UnsubscribeClientCommand(string Code, bool Confirm) : ICommand<UnsubscribeDto?>;

public sealed class UnsubscribeClientHandler(
    IClientMailRepository mails, IClientRepository clients, IContactLogRepository logs, SocialBrandService brands, ITenantContext tenant, TimeProvider time,
    IUnitOfWork uow) : ICommandHandler<UnsubscribeClientCommand, UnsubscribeDto?>
{
    public async ValueTask<UnsubscribeDto?> Handle(UnsubscribeClientCommand c, CancellationToken ct)
    {
        if (PublicPostLink.Parse(c.Code) is not { } id || await mails.FindInAnyTenantAsync(id, ct) is not { } message)
        {
            return null;
        }

        tenant.Use(message.TenantId);
        if (await clients.GetByIdAsync(message.ClientId, ct) is not { } client)
        {
            return null;
        }

        if (c.Confirm && client.AcceptsMessages)
        {
            client.SetAcceptsMessages(false);
            if (ContactLog.Create(null, client.Id, time.GetUtcNow(), ContactChannel.Email, "Pediu para não receber mensagens (link do e-mail).", null, "Cliente")
                is { IsSuccess: true } log)
            {
                logs.Add(log.Value);
            }

            await uow.SaveChangesAsync(ct);
        }

        var brand = (await brands.GetAsync(ct)).Brand;
        return new UnsubscribeDto(brand.Name, brand.AccentColor, !client.AcceptsMessages);
    }
}
