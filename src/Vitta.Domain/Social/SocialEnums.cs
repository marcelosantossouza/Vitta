namespace Vitta.Domain.Social;

/// <summary>Onde um post e publicado. Instagram e Facebook vem do mesmo login da Meta.</summary>
public enum SocialChannel
{
    Facebook = 1,
    Instagram = 2,
    GoogleBusiness = 3,
    /// <summary>Manual (#25): o corretor manda pelo proprio WhatsApp com um toque; a Vitta so lembra e registra.</summary>
    WhatsApp = 4,
}

/// <summary>Login que conecta canais: a Meta conecta Facebook + Instagram; o Google conecta a ficha do Meu Negocio.</summary>
public enum SocialNetwork
{
    Meta = 1,
    Google = 2,
}

public enum SocialTopicKind
{
    Insurer = 1,
    InsuranceType = 2,
    General = 3,

    /// <summary>Data comemorativa (Natal, Ano Novo...): post de homenagem, nao de venda.</summary>
    SpecialDate = 4,
}

public enum SocialTone
{
    Friendly = 1,
    Formal = 2,
}

/// <summary>
/// Draft: rascunho (da IA ou manual), nunca publicado sem aprovacao. Approved: na fila, sai no horario.
/// Publishing: ao menos um canal ainda tentando. Expired: rascunho cuja data passou sem aprovacao.
/// </summary>
public enum SocialPostStatus
{
    Draft = 1,
    Approved = 2,
    Publishing = 3,
    Published = 4,
    PartiallyPublished = 5,
    Failed = 6,
    Discarded = 7,
    Expired = 8,
}

public enum SocialTargetStatus
{
    Pending = 1,
    Publishing = 2,
    Published = 3,
    Failed = 4,
}

public enum SocialAccountStatus
{
    Active = 1,
    /// <summary>Token vencido ou revogado: o corretor precisa conectar de novo.</summary>
    NeedsReconnect = 2,
}

public static class SocialChannels
{
    /// <summary>Canal enviado pelo proprio corretor (sem API): nao precisa de conta conectada e nunca e publicado pelo robo.</summary>
    public static bool IsManual(this SocialChannel channel) => channel == SocialChannel.WhatsApp;

    public static SocialNetwork NetworkOf(this SocialChannel channel) =>
        channel == SocialChannel.GoogleBusiness ? SocialNetwork.Google : SocialNetwork.Meta;

    public static string Label(this SocialChannel channel) => channel switch
    {
        SocialChannel.Facebook => "Facebook",
        SocialChannel.Instagram => "Instagram",
        SocialChannel.GoogleBusiness => "Google Meu Negócio",
        SocialChannel.WhatsApp => "WhatsApp",
        _ => channel.ToString(),
    };
}
