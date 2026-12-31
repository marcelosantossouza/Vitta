using Vitta.Domain.Clients;
using Vitta.Domain.Common;

namespace Vitta.Domain.Settings;

/// <param name="Year">Ano da mensagem: o Ano Novo mandado em 31/12 ja e do ano seguinte.</param>
public sealed record DueOccasion(MessageOccasion Occasion, int Year);

/// <summary>
/// E-mails automaticos para os clientes (#17): aniversario, Natal e Ano Novo. Um registro por corretora; tudo desligado ate
/// o administrador ligar. O texto do aniversario e o mesmo do WhatsApp (SocialSettings).
/// </summary>
public sealed class ClientMailSettings : AggregateRoot, ITenantOwned
{
    /// <summary>Corretora dona do registro (preenchida pelo banco ao salvar).</summary>
    public Guid TenantId { get; private set; }

    public const int MessageMax = 700;
    public static readonly TimeOnly DefaultSendAt = new(9, 0);
    public static readonly TimeOnly EarliestSendAt = new(6, 0);
    public static readonly TimeOnly LatestSendAt = new(20, 0);

    /// <summary>Depois desta hora nao manda mais nada no dia (ninguem recebe parabens de madrugada se o servidor parou).</summary>
    public static readonly TimeOnly StopAt = new(21, 0);

    public const string DefaultChristmasMessage =
        "Olá, {nome}!\n\nQue o seu Natal seja de paz, saúde e muita união com quem você ama.\n\nObrigado pela confiança. Um abraço da {corretora}.";

    public const string DefaultNewYearMessage =
        "Olá, {nome}!\n\nQue o novo ano chegue com saúde, tranquilidade e bons motivos para comemorar.\n\nConte com a gente. Um abraço da {corretora}.";

    private ClientMailSettings() { } // EF

    public bool BirthdayEnabled { get; private set; }
    public bool ChristmasEnabled { get; private set; }
    public bool NewYearEnabled { get; private set; }

    /// <summary>Nulo = o texto do Vitta.</summary>
    public string? ChristmasMessage { get; private set; }
    public string? NewYearMessage { get; private set; }

    /// <summary>Horario de Brasilia em que os envios do dia comecam.</summary>
    public TimeOnly SendAt { get; private set; } = DefaultSendAt;

    public bool AnyEnabled => BirthdayEnabled || ChristmasEnabled || NewYearEnabled;

    public static ClientMailSettings CreateDefault() => new();

    public Result Update(bool birthday, bool christmas, bool newYear, string? christmasMessage, string? newYearMessage, TimeOnly sendAt)
    {
        if (sendAt < EarliestSendAt || sendAt > LatestSendAt)
        {
            return Error.Validation("ClientMail.SendAt", "Escolha um horário entre 06:00 e 20:00.");
        }

        if (christmasMessage?.Trim().Length > MessageMax || newYearMessage?.Trim().Length > MessageMax)
        {
            return Error.Validation("ClientMail.Message", $"A mensagem pode ter até {MessageMax} caracteres.");
        }

        BirthdayEnabled = birthday;
        ChristmasEnabled = christmas;
        NewYearEnabled = newYear;
        ChristmasMessage = Own(christmasMessage, DefaultChristmasMessage);
        NewYearMessage = Own(newYearMessage, DefaultNewYearMessage);
        SendAt = new TimeOnly(sendAt.Hour, sendAt.Minute);
        Touch();
        return Result.Success();
    }

    /// <summary>
    /// O que mandar agora, o aniversario primeiro. Natal sai em 24 e 25/12 e Ano Novo em 31/12 e 01/01: dois dias, para uma
    /// carteira grande caber no limite diario do servidor de e-mail.
    /// </summary>
    public IReadOnlyList<DueOccasion> DueAt(DateTime localNow)
    {
        var time = TimeOnly.FromDateTime(localNow);
        if (time < SendAt || time >= StopAt)
        {
            return [];
        }

        var due = new List<DueOccasion>();
        if (BirthdayEnabled)
        {
            due.Add(new DueOccasion(MessageOccasion.Birthday, localNow.Year));
        }

        if (ChristmasEnabled && localNow is { Month: 12, Day: 24 or 25 })
        {
            due.Add(new DueOccasion(MessageOccasion.Christmas, localNow.Year));
        }

        if (NewYearEnabled && localNow is ({ Month: 12, Day: 31 } or { Month: 1, Day: 1 }))
        {
            due.Add(new DueOccasion(MessageOccasion.NewYear, localNow.Month == 12 ? localNow.Year + 1 : localNow.Year));
        }

        return due;
    }

    private static string? Own(string? message, string standard)
    {
        var text = message?.ReplaceLineEndings("\n").Trim();
        return string.IsNullOrEmpty(text) || text == standard ? null : text;
    }
}
