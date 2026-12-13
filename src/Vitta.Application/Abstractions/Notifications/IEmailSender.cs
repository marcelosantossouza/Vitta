namespace Vitta.Application.Abstractions.Notifications;

/// <summary>Envio de e-mail (SMTP em Vitta.Infrastructure). Os dados do servidor ficam no ambiente (.env).</summary>
public interface IEmailSender
{
    /// <summary>Servidor, usuario, senha e remetente configurados.</summary>
    bool IsConfigured { get; }

    /// <summary>Remetente exibido na tela (ex.: vitta@seudominio.com.br).</summary>
    string? From { get; }

    /// <summary>Endereco publico da Vitta, para os links do e-mail (ex.: https://vitta.seudominio.com.br).</summary>
    string? AppUrl { get; }

    /// <summary>Servidor e remetente (sem a senha), para a area da Vitta.</summary>
    EmailServerInfo Server { get; }

    /// <summary>Lanca <see cref="EmailSendException"/> quando o servidor recusa ou nao responde.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <param name="ReplyTo">Resposta vai para a corretora (nulo = remetente da Vitta).</param>
public sealed record EmailMessage(IReadOnlyList<string> To, string Subject, string Html, string Text, string? ReplyTo = null);

/// <param name="FromName">Nome de exibicao efetivo (o da area da Vitta, ou o do .env).</param>
public sealed record EmailServerInfo(string? Host, int Port, string? Username, string? From, string FromName, bool Ssl);

/// <summary>Ajustes da area da Vitta que valem na hora para servicos de vida longa (e-mail, redes). Carregado ao iniciar.</summary>
public sealed class PlatformRuntime
{
    public string? EmailFromName { get; set; }
}

public sealed class EmailSendException(string message, Exception? inner = null) : Exception(message, inner);
