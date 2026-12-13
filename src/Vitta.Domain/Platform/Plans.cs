using Vitta.Domain.Common;
using Vitta.Domain.Tenants;

namespace Vitta.Domain.Platform;

/// <summary>Porte da corretora: define limites, preco e modulos.</summary>
public enum PlanTier
{
    Small = 1,
    Medium = 2,
    Large = 3,
}

/// <summary>Com que frequencia a analise da carteira com IA sai sozinha.</summary>
public enum AnalysisFrequency
{
    Monthly = 1,
    Weekly = 2,
}

public enum BillingCycle
{
    Monthly = 1,

    /// <summary>Anual: paga <see cref="PlanCatalog.AnnualMonthsCharged"/> meses e usa 12.</summary>
    Annual = 2,
}

/// <param name="MaxPolicies">Apolices ativas ate este numero (nulo = sem limite).</param>
/// <param name="IncludedUsers">Usuarios incluidos; cada um a mais custa <paramref name="ExtraUserPrice"/>.</param>
/// <param name="SetupFee">Implantacao (cobrada uma vez).</param>
public sealed record PlanDefinition(
    PlanTier Tier, string Name, int? MaxPolicies, int IncludedUsers, decimal MonthlyPrice, decimal ExtraUserPrice, decimal SetupFee,
    AnalysisFrequency AnalysisFrequency, IReadOnlyList<TenantModule> Modules, string? Tagline = null);

/// <summary>Preco calculado de uma corretora num plano.</summary>
/// <param name="Base">Mensalidade do plano (ou o preco de fundador).</param>
/// <param name="Monthly">Total por mes no plano mensal (base + usuarios extras).</param>
/// <param name="AnnualTotal">Total do plano anual (paga menos meses).</param>
public sealed record PlanPrice(
    PlanTier Tier, decimal Base, int Users, int ExtraUsers, decimal ExtraUserPrice, decimal ExtraUsersTotal, decimal Monthly, decimal AnnualTotal,
    decimal AnnualPerMonth, decimal SetupFee, bool Founder);

/// <summary>
/// Planos da Vitta e regras comerciais (teste gratis, anual, fundador, aviso de limite). Tudo editavel na area da Vitta;
/// fica guardado nas configuracoes da plataforma.
/// </summary>
/// <param name="OverLimitMonths">Meses seguidos acima do limite de apolices ate aparecer o aviso (nunca bloqueia).</param>
public sealed record PlanCatalog(
    IReadOnlyList<PlanDefinition> Plans, int TrialDays, int AnnualMonthsCharged, PlanTier FounderTier, decimal FounderPrice, int FounderMonths,
    int OverLimitMonths)
{
    public static readonly PlanCatalog Default = new(
    [
        new(PlanTier.Small, "Pequena", 300, 2, 117m, 29m, 0m, AnalysisFrequency.Monthly,
            [TenantModule.PortfolioAi, TenantModule.SpreadsheetAi], "Para começar a organizar a carteira"),
        new(PlanTier.Medium, "Média", 1500, 5, 197m, 29m, 300m, AnalysisFrequency.Weekly,
            [TenantModule.PortfolioAi, TenantModule.SpreadsheetAi, TenantModule.Growth], "Para crescer com prospecção e indicações"),
        new(PlanTier.Large, "Grande", null, 15, 397m, 19m, 800m, AnalysisFrequency.Weekly,
            [TenantModule.PortfolioAi, TenantModule.SpreadsheetAi, TenantModule.Growth, TenantModule.SocialAi], "Para equipes, com redes sociais com IA"),
    ], TrialDays: 14, AnnualMonthsCharged: 10, FounderTier: PlanTier.Medium, FounderPrice: 117m, FounderMonths: 12, OverLimitMonths: 2);

    public PlanDefinition Get(PlanTier tier) => Plans.FirstOrDefault(p => p.Tier == tier) ?? Default.Plans.First(p => p.Tier == tier);

    /// <summary>
    /// Porte da corretora: o plano que comporta as apolices ativas; se a equipe passa dos usuarios incluidos, sobe so quando
    /// o plano maior sai mais barato do que pagar os usuarios extras.
    /// </summary>
    public PlanTier Classify(int activePolicies, int users)
    {
        var byPolicies = FitByPolicies(activePolicies);
        return Plans.Where(p => p.Tier >= byPolicies)
            .OrderBy(p => Quote(p.Tier, users).Monthly).ThenBy(p => p.Tier)
            .First().Tier;
    }

    /// <summary>Plano que comporta as apolices ativas (usuarios a mais sao cobrados como extra, nao mudam o plano).</summary>
    public PlanTier FitByPolicies(int activePolicies) =>
        Plans.OrderBy(p => p.Tier).FirstOrDefault(p => p.MaxPolicies is null || activePolicies <= p.MaxPolicies)?.Tier ?? PlanTier.Large;

    public PlanPrice Quote(PlanTier tier, int users, decimal? founderPrice = null)
    {
        var plan = Get(tier);
        var basePrice = founderPrice ?? plan.MonthlyPrice;
        var extra = Math.Max(0, users - plan.IncludedUsers);
        var extraTotal = extra * plan.ExtraUserPrice;
        var monthly = basePrice + extraTotal;
        var annual = monthly * AnnualMonthsCharged;
        return new PlanPrice(tier, basePrice, users, extra, plan.ExtraUserPrice, extraTotal, monthly, annual, Math.Round(annual / 12m, 2),
            plan.SetupFee, founderPrice is not null);
    }

    public Result Validate()
    {
        if (Plans.Count != 3 || Plans.Select(p => p.Tier).Distinct().Count() != 3)
        {
            return Error.Validation("Plans.Invalid", "Informe os três planos (Pequena, Média e Grande).");
        }

        foreach (var p in Plans)
        {
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 40)
            {
                return Error.Validation("Plans.InvalidName", "Dê um nome a cada plano (até 40 caracteres).");
            }

            if (p.MonthlyPrice < 0 || p.ExtraUserPrice < 0 || p.SetupFee < 0 || p.IncludedUsers < 1 || p.MaxPolicies is < 1)
            {
                return Error.Validation("Plans.InvalidValues", $"Valores inválidos no plano {p.Name}: preços não podem ser negativos e precisa ter ao menos 1 usuário.");
            }
        }

        var ordered = Plans.OrderBy(p => p.Tier).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i - 1].MaxPolicies is not { } prev || (ordered[i].MaxPolicies is { } cur && cur <= prev))
            {
                return Error.Validation("Plans.InvalidLimits", "O limite de apólices precisa crescer do plano menor para o maior (o maior pode ficar sem limite).");
            }
        }

        if (TrialDays is < 0 or > 90 || AnnualMonthsCharged is < 1 or > 12 || FounderMonths is < 0 or > 60 || FounderPrice < 0 || OverLimitMonths is < 1 or > 12)
        {
            return Error.Validation("Plans.InvalidRules", "Regras inválidas: teste de 0 a 90 dias, anual de 1 a 12 meses pagos, fundador até 60 meses, aviso de 1 a 12 meses.");
        }

        return Result.Success();
    }

    /// <summary>Normaliza nomes e modulos (sem repetidos, na ordem).</summary>
    public PlanCatalog Normalized() => this with
    {
        Plans = Plans.OrderBy(p => p.Tier)
            .Select(p => p with { Name = p.Name.Trim(), Tagline = string.IsNullOrWhiteSpace(p.Tagline) ? null : p.Tagline.Trim(), Modules = p.Modules.Where(Enum.IsDefined).Distinct().Order().ToList() })
            .ToList(),
    };
}

/// <summary>
/// Retrato mensal do porte de cada corretora (maior numero visto no mes): base do aviso "passou do limite".
/// Nao e filtrado por corretora: so a Vitta e a propria corretora (pelo caso de uso) leem.
/// </summary>
public sealed class PlanUsage : Entity
{
    private PlanUsage() { } // EF

    public Guid TenantId { get; private set; }

    /// <summary>Primeiro dia do mes.</summary>
    public DateOnly Month { get; private set; }

    public int ActivePolicies { get; private set; }
    public int Users { get; private set; }

    public static PlanUsage Create(Guid tenantId, DateOnly month) =>
        new() { TenantId = tenantId, Month = new DateOnly(month.Year, month.Month, 1) };

    public void Raise(int activePolicies, int users)
    {
        ActivePolicies = Math.Max(ActivePolicies, activePolicies);
        Users = Math.Max(Users, users);
        Touch();
    }
}
