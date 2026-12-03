using System.Text.RegularExpressions;
using Vitta.Domain.Common;

namespace Vitta.Domain.Tenants;

/// <summary>Corretora que usa a Vitta. Cada dado do sistema pertence a uma.</summary>
public sealed partial class Tenant : AggregateRoot
{
    /// <summary>Corretora que ja existia antes da Vitta ser multi-corretora (todos os dados antigos foram para ela).</summary>
    public static readonly Guid DefaultId = Guid.Parse("0199a000-0000-7000-8000-0000000000b1");
    public const string DefaultName = "ARGleidson Corretora";
    public const string DefaultSlug = "argleidson";

    private Tenant() { } // EF

    public string Name { get; private set; } = null!;

    /// <summary>Identificador no endereco: {slug}.usevitta.duckdns.org. Nao muda depois de criado.</summary>
    public string Slug { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public static Result<Tenant> Create(string name, string slug, Guid? id = null)
    {
        var tenant = new Tenant { Id = id ?? Guid.CreateVersion7(), IsActive = true };
        var renamed = tenant.Rename(name);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        var normalized = NormalizeSlug(slug);
        if (!IsValidSlug(normalized))
        {
            return TenantErrors.InvalidSlug;
        }

        tenant.Slug = normalized;
        return tenant;
    }

    public static string NormalizeSlug(string? slug) => (slug ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsValidSlug(string slug) => slug.Length is >= 3 and <= 40 && SlugPattern().IsMatch(slug) && !Reserved.Contains(slug);

    /// <summary>Subdominios que nao podem virar corretora.</summary>
    private static readonly HashSet<string> Reserved = ["www", "api", "app", "admin", "mail", "smtp", "vitta"];

    public Result Rename(string name)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.Length is 0 or > 120)
        {
            return TenantErrors.InvalidName;
        }

        Name = n;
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

    [GeneratedRegex("^[a-z0-9]([a-z0-9-]*[a-z0-9])?$")]
    private static partial Regex SlugPattern();
}

public static class TenantErrors
{
    public static readonly Error InvalidName = Error.Validation("Tenant.InvalidName", "Informe o nome da corretora (até 120 caracteres).");
    public static readonly Error InvalidSlug = Error.Validation("Tenant.InvalidSlug",
        "Endereço inválido: use de 3 a 40 letras minúsculas, números ou hífen (ex.: corretora-silva).");
    public static readonly Error SlugAlreadyExists = Error.Conflict("Tenant.SlugAlreadyExists", "Já existe uma corretora com este endereço.");
    public static Error NotFound(Guid id) => Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
}
