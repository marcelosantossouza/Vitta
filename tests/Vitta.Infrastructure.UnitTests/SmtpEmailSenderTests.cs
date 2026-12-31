using Microsoft.Extensions.Options;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Infrastructure.Notifications;

namespace Vitta.Infrastructure.UnitTests;

public class SmtpEmailSenderTests
{
    [Fact]
    public void Build_OneMessagePerRecipient_InTo_WithReplyToAndUnsubscribe()
    {
        var sender = new SmtpEmailSender(Options.Create(new EmailOptions
        {
            Host = "smtp.gmail.com", Username = "vitta@example.com", Password = "x", From = "vitta@example.com", FromName = "Vitta",
        }), new PlatformRuntime(), new NoUsage());

        using var mail = sender.Build(new EmailMessage(["a@x.com", "b@x.com"], "Assunto", "<p>Oi</p>", "Oi"), "a@x.com");

        Assert.Equal("a@x.com", Assert.Single(mail.To).Address);
        Assert.Empty(mail.Bcc);
        Assert.Equal("vitta@example.com", Assert.Single(mail.ReplyToList).Address);
        Assert.Equal("Vitta", mail.From!.DisplayName);
        Assert.Equal("<mailto:vitta@example.com?subject=Descadastrar>", mail.Headers["List-Unsubscribe"]);
        Assert.Equal("text/html", Assert.Single(mail.AlternateViews).ContentType.MediaType);
    }

    [Fact]
    public void Build_UsesTenantReplyTo_AndPlatformFromName()
    {
        var runtime = new PlatformRuntime { EmailFromName = "Equipe Vitta" };
        var sender = new SmtpEmailSender(Options.Create(new EmailOptions
        {
            Host = "smtp.gmail.com", Username = "vitta@example.com", Password = "x", From = "vitta@example.com", FromName = "Vitta",
        }), runtime, new NoUsage());

        using var mail = sender.Build(new EmailMessage(["a@x.com"], "Assunto", "<p>Oi</p>", "Oi", ReplyTo: "contato@corretora.com"), "a@x.com");

        Assert.Equal("contato@corretora.com", Assert.Single(mail.ReplyToList).Address);
        Assert.Equal("Equipe Vitta", mail.From!.DisplayName);
    }

    [Fact]
    public void Build_ClientMail_ComesFromTheBroker_WithOneClickUnsubscribe()
    {
        var sender = new SmtpEmailSender(Options.Create(new EmailOptions
        {
            Host = "smtp.gmail.com", Username = "vitta@example.com", Password = "x", From = "vitta@example.com", FromName = "Vitta",
        }), new PlatformRuntime(), new NoUsage());

        using var mail = sender.Build(new EmailMessage(["a@x.com"], "Assunto", "<p>Oi</p>", "Oi", FromName: "Corretora X", UnsubscribeUrl: "https://v.test/sair"), "a@x.com");

        Assert.Equal("Corretora X", mail.From!.DisplayName);
        Assert.Equal("vitta@example.com", mail.From.Address);
        Assert.StartsWith("<https://v.test/sair>, <mailto:", mail.Headers["List-Unsubscribe"]);
        Assert.Equal("List-Unsubscribe=One-Click", mail.Headers["List-Unsubscribe-Post"]);
    }

    private sealed class NoUsage : Vitta.Application.Abstractions.Platform.IUsageRecorder
    {
        public Task RecordAsync(string metric, long count = 1, long inputTokens = 0, long outputTokens = 0, CancellationToken ct = default) => Task.CompletedTask;
    }
}
