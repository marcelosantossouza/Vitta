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
        }));

        using var mail = sender.Build(new EmailMessage(["a@x.com", "b@x.com"], "Assunto", "<p>Oi</p>", "Oi"), "a@x.com");

        Assert.Equal("a@x.com", Assert.Single(mail.To).Address);
        Assert.Empty(mail.Bcc);
        Assert.Equal("vitta@example.com", Assert.Single(mail.ReplyToList).Address);
        Assert.Equal("Vitta", mail.From!.DisplayName);
        Assert.Equal("<mailto:vitta@example.com?subject=Descadastrar>", mail.Headers["List-Unsubscribe"]);
        Assert.Equal("text/html", Assert.Single(mail.AlternateViews).ContentType.MediaType);
    }
}
