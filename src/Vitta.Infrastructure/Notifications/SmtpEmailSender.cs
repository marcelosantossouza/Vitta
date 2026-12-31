using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using Microsoft.Extensions.Options;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Platform;

namespace Vitta.Infrastructure.Notifications;

/// <summary>Configuracao "Email" (no .env de producao: Email__Host, Email__Username...).</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Ex.: smtp.hostinger.com</summary>
    public string? Host { get; init; }

    /// <summary>587 com STARTTLS (o SmtpClient do .NET nao suporta SSL implicito na 465).</summary>
    public int Port { get; init; } = 587;

    public string? Username { get; init; }
    public string? Password { get; init; }

    /// <summary>Remetente; normalmente o mesmo e-mail do usuario.</summary>
    public string? From { get; init; }

    public string FromName { get; init; } = "Vitta";
    public bool EnableSsl { get; init; } = true;

    /// <summary>Endereco publico da Vitta para os links do e-mail.</summary>
    public string? AppUrl { get; init; }
}

internal sealed class SmtpEmailSender(IOptions<EmailOptions> options, PlatformRuntime runtime, IUsageRecorder usage) : IEmailSender
{
    private readonly EmailOptions _o = options.Value;

    private string FromName => string.IsNullOrWhiteSpace(runtime.EmailFromName) ? _o.FromName : runtime.EmailFromName!;

    public EmailServerInfo Server => new(_o.Host, _o.Port, _o.Username, _o.From, FromName, _o.EnableSsl);

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_o.Host) && !string.IsNullOrWhiteSpace(_o.Username)
        && !string.IsNullOrWhiteSpace(_o.Password) && !string.IsNullOrWhiteSpace(_o.From);

    public string? From => _o.From;
    public string? AppUrl => _o.AppUrl;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            throw new EmailSendException("Envio de e-mail não configurado.");
        }

        using var smtp = new SmtpClient(_o.Host, _o.Port)
        {
            EnableSsl = _o.EnableSsl,
            Credentials = new NetworkCredential(_o.Username, _o.Password),
            Timeout = 30_000,
        };
        try
        {
            // Um e-mail por destinatario (ele no "Para"): copia oculta em massa pesa contra no filtro de spam.
            var failures = new List<string>();
            var rejected = true;
            foreach (var to in message.To.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var mail = Build(message, to);
                try
                {
                    await smtp.SendMailAsync(mail, cancellationToken);
                }
                catch (SmtpFailedRecipientException ex)
                {
                    failures.Add($"{to}: {ex.Message}");
                    rejected &= ex.StatusCode is SmtpStatusCode.MailboxUnavailable or SmtpStatusCode.MailboxNameNotAllowed
                        or SmtpStatusCode.UserNotLocalTryAlternatePath;
                }
            }

            var sent = message.To.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count() - failures.Count;
            if (sent > 0)
            {
                await usage.RecordAsync(Vitta.Domain.Platform.UsageCounter.Email, sent, ct: cancellationToken);
            }

            if (failures.Count > 0)
            {
                throw new EmailSendException($"Não foi possível enviar para {string.Join("; ", failures)}") { RecipientRejected = rejected };
            }
        }
        catch (SmtpException ex)
        {
            throw new EmailSendException(ex.Message, ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new EmailSendException(ex.Message, ex);
        }
    }

    /// <summary>Mensagem para um destinatario: texto + HTML, resposta para o remetente e cabecalho de descadastro.</summary>
    internal MailMessage Build(EmailMessage message, string to)
    {
        var from = new MailAddress(_o.From!, string.IsNullOrWhiteSpace(message.FromName) ? FromName : message.FromName);
        var mail = new MailMessage
        {
            From = from,
            Subject = message.Subject,
            Body = message.Text,
            IsBodyHtml = false,
        };
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.Html, null, MediaTypeNames.Text.Html));
        mail.To.Add(new MailAddress(to));
        mail.ReplyToList.Add(string.IsNullOrWhiteSpace(message.ReplyTo) ? from : new MailAddress(message.ReplyTo));
        var byMail = $"<mailto:{_o.From}?subject=Descadastrar>";
        if (message.UnsubscribeUrl is { } url)
        {
            // Gmail e Outlook mostram "Cancelar inscricao" ao lado do remetente (RFC 8058).
            mail.Headers.Add("List-Unsubscribe", $"<{url}>, {byMail}");
            mail.Headers.Add("List-Unsubscribe-Post", "List-Unsubscribe=One-Click");
        }
        else
        {
            mail.Headers.Add("List-Unsubscribe", byMail);
        }

        return mail;
    }
}
