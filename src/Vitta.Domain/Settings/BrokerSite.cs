using System.Text.RegularExpressions;
using Vitta.Domain.Common;

namespace Vitta.Domain.Settings;

/// <summary>Dados da home page publica da corretora. Nome e WhatsApp vem da pagina de captacao.</summary>
/// <param name="HomeTitle">Vazio = o titulo da pagina de captacao.</param>
/// <param name="HomeSubtitle">Vazio = o texto padrao.</param>
public sealed record BrokerSiteData(
    bool Enabled, string? Host, string? About, string? Address, string? Phone, string? Email, string? Hours,
    string? Instagram, string? Facebook, string? LinkedIn, string? Susep, string? Cnpj, IReadOnlyList<string>? Products, string? AccentColor,
    string? HomeTitle = null, string? HomeSubtitle = null);

/// <summary>Home page da corretora (uma por corretora).</summary>
public sealed partial class BrokerSite : AggregateRoot, ITenantOwned
{
    /// <summary>Corretora dona do registro (preenchida pelo banco ao salvar).</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Cor padrao de quem ainda nao escolheu (nao e o verde do Vitta).</summary>
    public const string DefaultAccent = BrandColors.Default;

    private BrokerSite() { } // EF

    public bool Enabled { get; private set; }

    /// <summary>Endereco onde a home abre na raiz (ex.: argleidson.usevitta.duckdns.org). Vazio = so em /corretora.</summary>
    public string? Host { get; private set; }

    public const int HomeTitleMax = 150;
    public const int HomeSubtitleMax = 300;

    /// <summary>Titulo da home (#7). Nulo = o titulo da pagina de captacao.</summary>
    public string? HomeTitle { get; private set; }

    /// <summary>Subtitulo da home (#7). Nulo = o texto padrao da pagina.</summary>
    public string? HomeSubtitle { get; private set; }

    public string? About { get; private set; }
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Hours { get; private set; }
    public string? Instagram { get; private set; }
    public string? Facebook { get; private set; }
    public string? LinkedIn { get; private set; }
    public string? Susep { get; private set; }
    public string? Cnpj { get; private set; }

    /// <summary>Produtos, um por linha.</summary>
    public string? ProductsText { get; private set; }

    public string AccentColor { get; private set; } = DefaultAccent;

    /// <summary>Quando a corretora escolheu a cor (nulo = ainda nao escolheu: o primeiro acesso pergunta).</summary>
    public DateTimeOffset? BrandChosenAt { get; private set; }

    /// <summary>Cor da marca escolhida no primeiro acesso, no cadastro ou pela equipe da Vitta.</summary>
    public Result SetBrand(string? color, DateTimeOffset now)
    {
        var normalized = BrandColors.Normalize(color);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        AccentColor = normalized.Value;
        BrandChosenAt = now;
        Touch();
        return Result.Success();
    }

    /// <summary>"Agora nao": mantem a cor atual e para de perguntar.</summary>
    public void KeepBrand(DateTimeOffset now)
    {
        BrandChosenAt ??= now;
        Touch();
    }

    public IReadOnlyList<string> Products =>
        (ProductsText ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static BrokerSite CreateDefault() => new();

    private static readonly Error InvalidHost =
        Error.Validation("Site.InvalidHost", "Endereço inválido. Use só o domínio, ex.: corretora.seudominio.com.br");

    public static string? NormalizeHost(string? host) =>
        Clean(host, 120)?.ToLowerInvariant().Replace("https://", "").Replace("http://", "").TrimEnd('/');

    /// <summary>Dominio proprio (a equipe da Vitta define pela area da Vitta). Vazio remove.</summary>
    public Result SetHost(string? value)
    {
        var host = NormalizeHost(value);
        if (host is not null && !HostPattern().IsMatch(host))
        {
            return InvalidHost;
        }

        Host = host;
        Touch();
        return Result.Success();
    }

    public Result Update(BrokerSiteData d)
    {
        var host = NormalizeHost(d.Host);
        if (host is not null && !HostPattern().IsMatch(host))
        {
            return InvalidHost;
        }

        var email = Clean(d.Email, 200);
        if (email is not null && !email.Contains('@'))
        {
            return Error.Validation("Site.InvalidEmail", "E-mail inválido.");
        }

        var color = Clean(d.AccentColor, 7);
        if (color is not null)
        {
            var normalized = BrandColors.Normalize(color);
            if (normalized.IsFailure)
            {
                return normalized.Error;
            }

            color = normalized.Value;
        }

        Enabled = d.Enabled;
        Host = host;
        HomeTitle = Clean(d.HomeTitle?.ReplaceLineEndings(" "), HomeTitleMax);
        HomeSubtitle = Clean(d.HomeSubtitle?.ReplaceLineEndings(" "), HomeSubtitleMax);
        About = Clean(d.About, 2000);
        Address = Clean(d.Address, 250);
        Phone = Clean(d.Phone, 30);
        Email = email;
        Hours = Clean(d.Hours, 120);
        Instagram = Social(d.Instagram, "https://instagram.com/");
        Facebook = Social(d.Facebook, "https://facebook.com/");
        LinkedIn = Social(d.LinkedIn, "https://linkedin.com/in/");
        Susep = Clean(d.Susep, 30);
        Cnpj = Clean(d.Cnpj, 20);
        var products = (d.Products ?? []).Select(p => p.Trim()).Where(p => p.Length > 0).Take(12).Select(p => p.Length > 80 ? p[..80] : p);
        ProductsText = Clean(string.Join('\n', products), 1100);
        if (color is not null && color != AccentColor)
        {
            BrandChosenAt ??= DateTimeOffset.UtcNow;
        }

        AccentColor = color ?? AccentColor;
        Touch();
        return Result.Success();
    }

    /// <summary>"@corretora" ou "corretora" vira link completo; links completos ficam como estao.</summary>
    private static string? Social(string? value, string prefix)
    {
        var v = Clean(value, 200);
        if (v is null)
        {
            return null;
        }

        return v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? v : prefix + v.TrimStart('@');
    }

    private static string? Clean(string? v, int max)
    {
        var t = v?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
    }

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")]
    private static partial Regex HostPattern();
}

/// <summary>Imagem da home (logo ou capa), guardada no banco: entra no backup sem configurar nada.</summary>
public sealed class SiteImage : Entity, ITenantOwned
{
    /// <summary>Corretora dona do registro (preenchida pelo banco ao salvar).</summary>
    public Guid TenantId { get; private set; }

    public const int MaxBytes = 1_500_000;
    public static readonly string[] Kinds = ["logo", "cover"];

    private SiteImage() { } // EF

    public string Kind { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public byte[] Data { get; private set; } = [];

    public static Result<SiteImage> Create(string kind, byte[] data)
    {
        var image = new SiteImage { Kind = kind };
        var result = image.Replace(data);
        return result.IsFailure ? result.Error : image;
    }

    public Result Replace(byte[] data)
    {
        if (data.Length is 0 or > MaxBytes)
        {
            return Error.Validation("Site.ImageSize", "Imagem muito grande (máximo 1,5 MB).");
        }

        var type = Sniff(data);
        if (type is null)
        {
            return Error.Validation("Site.ImageType", "Use uma imagem PNG, JPG ou WebP.");
        }

        ContentType = type;
        Data = data;
        Touch();
        return Result.Success();
    }

    /// <summary>Tipo pelo conteudo (nao confia na extensao/nome enviado).</summary>
    private static string? Sniff(byte[] d) =>
        d.Length < 12 ? null
        : d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47 ? "image/png"
        : d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF ? "image/jpeg"
        : d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P' ? "image/webp"
        : null;
}
