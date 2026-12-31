using System.Text.RegularExpressions;
using Vitta.Domain.Common;

namespace Vitta.Domain.Tenants;

/// <summary>Corretora que usa a Vitta. Cada dado do sistema pertence a uma.</summary>
public sealed partial class Tenant : AggregateRoot
{
    /// <summary>
    /// Corretora que ja existia antes da Vitta ser multi-corretora (todos os dados antigos foram para ela). O nome e o
    /// endereco dela sao dados comuns, editaveis na area da Vitta; so o Id fica fixo (a migration MultiTenant usa).
    /// </summary>
    public static readonly Guid DefaultId = Guid.Parse("0199a000-0000-7000-8000-0000000000b1");

    private Tenant() { } // EF

    public string Name { get; private set; } = null!;

    /// <summary>Identificador no endereco: {slug}.usevitta.duckdns.org. Nao muda depois de criado.</summary>
    public string Slug { get; private set; } = null!;

    /// <summary>Ativa, em teste ou suspensa. Suspensa: ninguem dela entra e as paginas publicas saem do ar.</summary>
    public TenantStatus Status { get; private set; }

    public bool IsActive => Status != TenantStatus.Suspended;

    /// <summary>Administrador principal (contato da Vitta com a corretora). Nulo = o primeiro administrador ativo.</summary>
    public Guid? PrimaryAdminUserId { get; private set; }

    private List<TenantModule> _modules = [];

    /// <summary>Modulos liberados pela Vitta (recursos pagos, como a IA). A API recusa o que nao estiver aqui.</summary>
    public IReadOnlyList<TenantModule> Modules => _modules;

    /// <summary>Plano contratado (no teste gratis: o plano pretendido). Nulo = sem plano definido (corretora antiga).</summary>
    public Platform.PlanTier? Plan { get; private set; }

    public Platform.BillingCycle BillingCycle { get; private set; } = Platform.BillingCycle.Monthly;

    /// <summary>Fim do teste gratis (nulo = sem data).</summary>
    public DateTimeOffset? TrialEndsAt { get; private set; }

    /// <summary>Preco de fundador (mensalidade garantida) ate <see cref="FounderUntil"/>.</summary>
    public decimal? FounderPrice { get; private set; }

    public DateOnly? FounderUntil { get; private set; }

    /// <summary>Conta cancelada pela corretora (ou pela Vitta): fica so leitura; os dados nunca sao apagados.</summary>
    public DateTimeOffset? CanceledAt { get; private set; }

    public string? CancelReason { get; private set; }

    public bool IsCanceled => CanceledAt is not null;

    public void Cancel(string? reason, DateTimeOffset now)
    {
        if (CanceledAt is not null)
        {
            return;
        }

        CanceledAt = now;
        var r = (reason ?? string.Empty).Trim();
        CancelReason = r.Length == 0 ? null : r[..Math.Min(r.Length, 500)];
        Touch();
    }

    public void Reactivate()
    {
        CanceledAt = null;
        CancelReason = null;
        Touch();
    }

    /// <summary>Em teste gratis valendo (tudo liberado).</summary>
    public bool InTrial(DateTimeOffset now) => Status == TenantStatus.Trial && (TrialEndsAt is null || TrialEndsAt > now);

    /// <summary>Teste gratis que ja acabou (ainda sem plano pago ativo).</summary>
    public bool TrialExpired(DateTimeOffset now) => Status == TenantStatus.Trial && TrialEndsAt is { } end && end <= now;

    /// <summary>Preco de fundador valendo hoje.</summary>
    public decimal? FounderPriceOn(DateOnly today) => FounderPrice is { } price && (FounderUntil is null || FounderUntil >= today) ? price : null;

    /// <summary>Troca o plano e libera os modulos dele.</summary>
    public void SetPlan(Platform.PlanTier tier, Platform.BillingCycle cycle, IEnumerable<TenantModule> modules)
    {
        Plan = tier;
        BillingCycle = cycle;
        SetModules(modules);
    }

    public void SetBillingCycle(Platform.BillingCycle cycle)
    {
        BillingCycle = cycle;
        Touch();
    }

    public void SetTrialEnd(DateTimeOffset? endsAt)
    {
        TrialEndsAt = endsAt;
        Touch();
    }

    public Result SetFounder(decimal? price, DateOnly? until)
    {
        if (price is < 0)
        {
            return Error.Validation("Tenant.InvalidFounderPrice", "Preço de fundador inválido.");
        }

        FounderPrice = price;
        FounderUntil = price is null ? null : until;
        Touch();
        return Result.Success();
    }

    public static Result<Tenant> Create(string name, string slug, Guid? id = null)
    {
        var tenant = new Tenant { Id = id ?? Guid.CreateVersion7(), Status = TenantStatus.Active, _modules = [.. TenantModules.All] };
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

    /// <summary>Muda o endereco ({slug}.dominio). Links antigos param de funcionar.</summary>
    public Result ChangeSlug(string slug)
    {
        var normalized = NormalizeSlug(slug);
        if (!IsValidSlug(normalized))
        {
            return TenantErrors.InvalidSlug;
        }

        Slug = normalized;
        Touch();
        return Result.Success();
    }

    public Result SetStatus(TenantStatus status)
    {
        if (!Enum.IsDefined(status))
        {
            return TenantErrors.InvalidStatus;
        }

        Status = status;
        Touch();
        return Result.Success();
    }

    public void Activate() => SetStatus(TenantStatus.Active);

    public void Deactivate() => SetStatus(TenantStatus.Suspended);

    public void SetPrimaryAdmin(Guid? userId)
    {
        PrimaryAdminUserId = userId;
        Touch();
    }

    /// <summary>
    /// Quando a propria corretora desligou a IA do Vitta (#24); nulo = ligada, o padrao. O plano e os modulos nao mudam e
    /// nada e apagado: a API so recusa os recursos de IA ate ela religar.
    /// </summary>
    public DateTimeOffset? AiTurnedOffAt { get; private set; }

    public bool AiTurnedOff => AiTurnedOffAt is not null;

    /// <summary>Liga ou desliga a IA. Falso = ja estava assim.</summary>
    public bool SetAi(bool enabled, DateTimeOffset now)
    {
        if (enabled != AiTurnedOff)
        {
            return false;
        }

        AiTurnedOffAt = enabled ? null : now;
        Touch();
        return true;
    }

    public bool HasModule(TenantModule module) => _modules.Contains(module);

    public void SetModules(IEnumerable<TenantModule> modules)
    {
        _modules = modules.Where(Enum.IsDefined).Distinct().Order().ToList();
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
    public static readonly Error InvalidStatus = Error.Validation("Tenant.InvalidStatus", "Situação inválida.");
    public static readonly Error SlugAlreadyExists = Error.Conflict("Tenant.SlugAlreadyExists", "Já existe uma corretora com este endereço.");
    public static Error NotFound(Guid id) => Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
}

public enum TenantStatus
{
    Active = 1,

    /// <summary>Teste gratis (tudo liberado ate o fim do teste).</summary>
    Trial = 2,

    Suspended = 3,
}

/// <summary>Recursos pagos que a Vitta libera por corretora.</summary>
public enum TenantModule
{
    /// <summary>Analise da carteira com IA.</summary>
    PortfolioAi = 1,

    /// <summary>Posts das redes sociais escritos pela IA (gerar e refazer).</summary>
    SocialAi = 2,

    /// <summary>Leitura de planilhas com IA (sugestao de modelo de importacao).</summary>
    SpreadsheetAi = 3,

    /// <summary>Prospeccao, indicacoes e pagina de captacao.</summary>
    Growth = 4,
}

public static class TenantModules
{
    public static readonly IReadOnlyList<TenantModule> All = Enum.GetValues<TenantModule>();

    public static string Label(TenantModule module) => module switch
    {
        TenantModule.PortfolioAi => "Análise da carteira com IA",
        TenantModule.SocialAi => "Redes sociais com IA",
        TenantModule.SpreadsheetAi => "Leitura de planilhas com IA",
        TenantModule.Growth => "Prospecção, indicações e captação",
        _ => module.ToString(),
    };

    /// <summary>Modulos que mandam dados para a IA (os que a corretora desliga no interruptor).</summary>
    public static bool UsesAi(TenantModule module) => module is TenantModule.PortfolioAi or TenantModule.SocialAi or TenantModule.SpreadsheetAi;

    public static readonly Error AiTurnedOff = Error.Forbidden("Module.AiTurnedOff",
        "A IA está desligada pela sua corretora. O administrador pode religar em Configurações → Inteligência artificial.");

    public static Error NotEnabled(TenantModule module) => Error.Forbidden("Module.NotEnabled",
        $"{Label(module)} não está no plano da sua corretora. Fale com a Vitta para liberar.");
}
