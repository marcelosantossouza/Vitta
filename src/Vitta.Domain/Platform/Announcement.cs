using Vitta.Domain.Common;

namespace Vitta.Domain.Platform;

/// <summary>Comunicado da Vitta para as corretoras: por e-mail (administradores) e/ou aviso dentro do sistema.</summary>
public sealed class Announcement : AggregateRoot
{
    private Announcement() { } // EF

    public string Title { get; private set; } = null!;
    public string Body { get; private set; } = null!;

    /// <summary>Faixa no topo do sistema para os usuarios das corretoras ate <see cref="ShowUntil"/>.</summary>
    public bool ShowInApp { get; private set; }

    public DateTimeOffset? ShowUntil { get; private set; }

    /// <summary>Quantos e-mails sairam (zero = nao foi por e-mail).</summary>
    public int EmailsSent { get; private set; }

    public string CreatedBy { get; private set; } = null!;

    public static Result<Announcement> Create(string title, string body, bool showInApp, DateTimeOffset? showUntil, string createdBy)
    {
        var t = (title ?? string.Empty).Trim();
        var b = (body ?? string.Empty).Trim();
        if (t.Length is 0 or > 120)
        {
            return Error.Validation("Announcement.InvalidTitle", "Título com até 120 caracteres.");
        }

        if (b.Length is 0 or > 5000)
        {
            return Error.Validation("Announcement.InvalidBody", "Escreva a mensagem (até 5000 caracteres).");
        }

        return new Announcement { Title = t, Body = b, ShowInApp = showInApp, ShowUntil = showUntil, CreatedBy = createdBy };
    }

    public void MarkEmailed(int count)
    {
        EmailsSent = count;
        Touch();
    }

    public void Hide()
    {
        ShowInApp = false;
        Touch();
    }

    public bool IsVisible(DateTimeOffset now) => ShowInApp && (ShowUntil is null || ShowUntil > now);
}
