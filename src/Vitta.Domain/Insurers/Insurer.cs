using Vitta.Domain.Common;

namespace Vitta.Domain.Insurers;

/// <summary>Seguradora parceira (ex.: MAG/Mongeral, Prudential, Icatu...).</summary>
public sealed class Insurer : AggregateRoot
{
    private Insurer() { } // EF

    private Insurer(Guid id, string code, string name)
    {
        Id = id;
        Code = code;
        Name = name;
        IsActive = true;
    }

    /// <summary>Codigo curto e estavel usado em integracoes/importacoes (ex.: "MAG").</summary>
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public bool IsActive { get; private set; }

    /// <summary>Logo (PNG/JPEG/WebP/SVG pequeno) mostrado nas telas. Nulo = sigla.</summary>
    public byte[]? Logo { get; private set; }
    public string? LogoContentType { get; private set; }

    /// <summary>Muda a cada troca de logo (vai na URL, para o navegador nao usar a antiga do cache).</summary>
    public int LogoVersion { get; private set; }

    public const int MaxLogoBytes = 300 * 1024;

    public static Insurer Create(string code, string name, Guid? id = null) =>
        new(id ?? Guid.CreateVersion7(), code.Trim().ToUpperInvariant(), name.Trim());

    public static Error NotFound(Guid id) => Error.NotFound("Insurer.NotFound", "Seguradora não encontrada.");
    public static readonly Error CodeAlreadyExists = Error.Conflict("Insurer.CodeAlreadyExists", "Já existe uma seguradora com este código.");

    public static readonly Error InvalidName = Error.Validation("Insurer.InvalidName", "Informe o nome (até 120 caracteres).");
    public static readonly Error InvalidLogo = Error.Validation("Insurer.InvalidLogo", "Logo em PNG, JPG, WebP ou SVG com até 300 KB.");

    public Result Rename(string name)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.Length is 0 or > 120)
        {
            return InvalidName;
        }

        Name = n;
        Touch();
        return Result.Success();
    }

    public Result SetLogo(byte[]? data, string? contentType)
    {
        if (data is null || data.Length == 0)
        {
            Logo = null;
            LogoContentType = null;
        }
        else
        {
            if (data.Length > MaxLogoBytes || contentType is not ("image/png" or "image/jpeg" or "image/webp" or "image/svg+xml"))
            {
                return InvalidLogo;
            }

            Logo = data;
            LogoContentType = contentType;
        }

        LogoVersion++;
        Touch();
        return Result.Success();
    }

    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        Touch();
    }
}
