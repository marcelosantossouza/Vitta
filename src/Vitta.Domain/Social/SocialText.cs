using System.Text;
using System.Text.RegularExpressions;
using Vitta.Domain.Common;

namespace Vitta.Domain.Social;

/// <summary>Dados da marca usados na arte e no rodape da legenda.</summary>
/// <param name="Susep">Registro SUSEP da corretora (Site). Sem ele nenhum post e aprovado.</param>
/// <param name="Handle">O que aparece no rodape da arte: site ou @ do Instagram.</param>
public sealed record SocialBrand(string Name, string? Susep, string AccentColor, string? Handle, string? SiteUrl);

/// <summary>Regras de texto: limites das redes, hashtags, rodape SUSEP e avisos de conteudo regulado.</summary>
public static partial class SocialText
{
    public const int HeadlineMax = 70;
    public const int SubtitleMax = 120;
    /// <summary>Instagram aceita 2.200 caracteres; sobra espaco para hashtags e rodape.</summary>
    public const int CaptionMax = 1800;
    /// <summary>Limite do Google Meu Negocio (localPosts.summary) e 1.500, rodape incluido.</summary>
    public const int GoogleSummaryMax = 1300;
    public const int PhotoQueryMax = 100;
    public const int InstagramCaptionLimit = 2200;
    public const int GoogleLimit = 1500;

    /// <summary>"#seguro, vida  protecao" vira ["#seguro", "#vida", "#protecao"].</summary>
    public static IEnumerable<string> NormalizeHashtags(IEnumerable<string>? tags) =>
        (tags ?? [])
            .SelectMany(t => (t ?? string.Empty).Split([' ', ',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries))
            .Select(t => "#" + HashtagChars().Replace(t.TrimStart('#'), string.Empty))
            .Where(t => t.Length is > 1 and <= 40)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Linha fixa que a Vitta coloca no fim de toda legenda e na arte. O corretor nao consegue remover.</summary>
    public static string SusepFooter(SocialBrand brand) =>
        string.IsNullOrWhiteSpace(brand.Susep)
            ? $"{brand.Name} · Corretora de seguros"
            : $"{brand.Name} · Corretora de seguros · SUSEP nº {brand.Susep!.Trim()}";

    /// <summary>Legenda do Instagram/Facebook: texto + link do site + hashtags + rodape SUSEP.</summary>
    public static string BuildCaption(string caption, IEnumerable<string> hashtags, SocialBrand brand)
    {
        var text0 = caption.Trim();
        var site = SiteLink(brand);
        if (site is not null)
        {
            // Legendas antigas da IA mandavam para o "link da bio": a corretora tem site, entao o convite vai para ele.
            text0 = BioLink().Replace(text0, "site");
        }

        var sb = new StringBuilder(text0);
        if (site is not null && !text0.Contains(site, StringComparison.OrdinalIgnoreCase))
        {
            sb.Append("\n\n🌐 ").Append(site);
        }

        var tags = string.Join(' ', hashtags);
        if (tags.Length > 0)
        {
            sb.Append("\n\n").Append(tags);
        }

        sb.Append("\n\n").Append(SusepFooter(brand));
        var text = sb.ToString();
        return text.Length <= InstagramCaptionLimit ? text : text[..InstagramCaptionLimit];
    }

    /// <summary>Texto do WhatsApp: legenda + link do site (clicavel no WhatsApp) + ate 3 hashtags, sem rodape SUSEP.</summary>
    public static string BuildWhatsAppText(string caption, IEnumerable<string> hashtags, SocialBrand brand)
    {
        var text = caption.Trim();
        var site = SiteLink(brand);
        var sb = new StringBuilder(site is null ? text : BioLink().Replace(text, "site"));
        if (site is not null && !text.Contains(site, StringComparison.OrdinalIgnoreCase))
        {
            sb.Append("\n\n🌐 https://").Append(site);
        }

        var tags = string.Join(' ', hashtags.Take(3));
        if (tags.Length > 0)
        {
            sb.Append("\n\n").Append(tags);
        }

        return sb.ToString();
    }

    /// <summary>Endereco do site sem "https://" (fica mais limpo na legenda), ou nulo sem site.</summary>
    public static string? SiteLink(SocialBrand brand)
    {
        if (!Uri.TryCreate(brand.SiteUrl?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var path = uri.AbsolutePath == "/" ? string.Empty : uri.AbsolutePath.TrimEnd('/');
        return uri.Host + path;
    }

    [GeneratedRegex(@"\blink\s+(?:d|n)a\s+bio\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BioLink();

    /// <summary>Texto do Google (sem hashtags, que la nao funcionam) + rodape.</summary>
    public static string BuildGoogleText(string summary, SocialBrand brand)
    {
        var text = $"{summary.Trim()}\n\n{SusepFooter(brand)}";
        return text.Length <= GoogleLimit ? text : text[..GoogleLimit];
    }

    private static readonly (Regex Pattern, string Warning)[] RiskyTerms =
    [
        (Risk(@"\bgarantid[oa]s?\b"), "Evite \"garantido\": cobertura e indenização dependem das condições gerais da apólice."),
        (Risk(@"\brendimento|rentabilidade|lucro\b"), "Não fale em rendimento ou rentabilidade (previdência e seguros têm regras próprias da SUSEP)."),
        (Risk(@"\bmelhor seguro|melhor seguradora|o mais barato|mais barato do mercado\b"), "Evite superlativos e comparações (\"o melhor\", \"o mais barato\")."),
        (Risk(@"\bsem car[eê]ncia\b"), "\"Sem carência\" depende do produto: confirme nas condições gerais antes de publicar."),
        (Risk(@"\bcobre tudo|cobertura total|qualquer situa[cç][aã]o\b"), "Não prometa cobertura total: há exclusões e limites na apólice."),
        (Risk(@"R\$\s?\d"), "Valores em reais podem mudar com idade, perfil e seguradora: prefira \"faça uma simulação\"."),
        (Risk(@"\b\d{1,3}(,\d+)?\s?%"), "Percentuais (desconto, rentabilidade) precisam de fonte e condições: confirme antes de publicar."),
        (Risk(@"\bgr[aá]tis\b"), "Evite \"grátis\" em seguro; descreva o benefício e as condições."),
    ];

    /// <summary>Avisos (nao bloqueiam): o corretor decide, mas fica sabendo.</summary>
    public static IReadOnlyList<string> ComplianceWarnings(params string?[] texts)
    {
        var all = string.Join('\n', texts.Where(t => t is not null));
        return RiskyTerms.Where(r => r.Pattern.IsMatch(all)).Select(r => r.Warning).ToList();
    }

    internal static string? Clean(string? value, int max, bool multiline = false)
    {
        var t = value?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        if (!multiline)
        {
            t = t.ReplaceLineEndings(" ");
        }

        return t.Length > max ? t[..max].TrimEnd() : t;
    }

    private static Regex Risk(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"[^\p{L}\p{Nd}_]")]
    private static partial Regex HashtagChars();
}

public static class SocialErrors
{
    public static readonly Error PhotoRequired = Error.Validation("Social.PhotoRequired", "Escolha uma foto.");
    public static readonly Error PhotoNotFound = Error.NotFound("Social.PhotoNotFound", "Foto não encontrada no banco de imagens. Escolha outra.");
    public static readonly Error PhotosDisabled = Error.Validation("Social.PhotosDisabled",
        "As fotos estão desligadas: falta a chave do banco de imagens (PEXELS_API_KEY) no servidor.");
    public static Error PhotoUnavailable(string detail) => Error.Validation("Social.PhotoUnavailable",
        $"Não deu para buscar a foto agora ({detail}). Tente de novo em instantes.");
    public static readonly Error InvalidFrequency = Error.Validation("Social.InvalidFrequency", "Posts por semana: de 1 a 7.");
    public static readonly Error WeekdaysRequired = Error.Validation("Social.WeekdaysRequired", "Escolha ao menos um dia da semana.");
    public static readonly Error InvalidTone = Error.Validation("Social.InvalidTone", "Tom inválido.");
    public static readonly Error InvalidAutoGenerateDays = Error.Validation("Social.InvalidAutoGenerateDays", "Geração automática: de 7 a 30 dias à frente.");
    public static readonly Error InvalidInsuranceType = Error.Validation("Social.InvalidInsuranceType", "Tipo de seguro desconhecido.");
    public static readonly Error TopicsRequired = Error.Validation("Social.TopicsRequired", "Escolha ao menos um assunto (seguradora, tipo de seguro ou assunto geral).");
    public static readonly Error TooManyTopics = Error.Validation("Social.TooManyTopics", $"Use no máximo {SocialSettings.MaxTopics} assuntos.");
    public static readonly Error ChannelsRequired = Error.Validation("Social.ChannelsRequired", "Escolha ao menos uma rede.");
    public static readonly Error HeadlineRequired = Error.Validation("Social.HeadlineRequired", "Informe o título da arte.");
    public static readonly Error CaptionRequired = Error.Validation("Social.CaptionRequired", "Informe a legenda.");
    public static readonly Error TopicRequired = Error.Validation("Social.TopicRequired", "Informe o assunto do post.");
    public static readonly Error NotEditable = Error.Conflict("Social.NotEditable", "Este post já foi publicado (ou descartado) e não pode ser alterado.");
    public static readonly Error NotDraft = Error.Conflict("Social.NotDraft", "Só rascunhos podem ser aprovados.");
    public static readonly Error CannotReopen = Error.Conflict("Social.CannotReopen",
        "Só dá para reabrir um post que saiu apenas pelo WhatsApp. Se ele já está no Instagram, Facebook ou Google, use Duplicar.");
    public static readonly Error NotApproved = Error.Conflict("Social.NotApproved", "Este post não está aprovado.");
    public static readonly Error SusepRequired = Error.Validation("Social.SusepRequired",
        "Cadastre o registro SUSEP da corretora em Configurações → Site antes de aprovar posts (ele vai no rodapé da arte e da legenda).");
    public static readonly Error ScheduledInPast = Error.Validation("Social.ScheduledInPast", "A data do post já passou: escolha um novo horário.");
    public static readonly Error NothingToRetry = Error.Conflict("Social.NothingToRetry", "Não há rede com falha para tentar de novo.");
    public static readonly Error PostNotFound = Error.NotFound("Social.PostNotFound", "Post não encontrado.");
    public static readonly Error ChannelNotConnected = Error.Validation("Social.ChannelNotConnected", "Conecte a rede em Configurações → Redes sociais antes de aprovar.");
}
