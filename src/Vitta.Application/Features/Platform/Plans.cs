using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Common;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Platform;

// Planos (#18): Pequena, Media e Grande por apolices ativas e usuarios. Limite de apolices so gera aviso (nunca bloqueia);
// usuario a mais e cobrado como extra. Tudo configuravel na area da Vitta.

/// <summary>Le o catalogo de planos (configurado na area da Vitta ou o padrao).</summary>
public sealed class PlanCatalogProvider(IPlatformSettingsRepository settings)
{
    public async Task<PlanCatalog> GetAsync(CancellationToken ct = default) => (await settings.GetAsync(ct))?.Plans ?? PlanCatalog.Default;
}

public sealed record PlanModuleDto(TenantModule Module, string Label);

/// <summary>Mes do historico de porte.</summary>
public sealed record PlanMonthDto(DateOnly Month, int ActivePolicies, int Users, bool OverLimit);

/// <summary>Situacao do plano de uma corretora.</summary>
/// <param name="Tier">Nulo = sem plano definido.</param>
/// <param name="OverLimitMonths">Meses seguidos (ate o atual) acima do limite de apolices.</param>
/// <param name="Warning">Passou do limite pelo numero de meses das regras: mostra aviso e sugestao (sem bloquear).</param>
public sealed record TenantPlanDto(
    PlanTier? Tier, string? Name, BillingCycle Cycle, TenantStatus Status, bool InTrial, bool TrialExpired, DateTimeOffset? TrialEndsAt,
    int? TrialDaysLeft, int ActivePolicies, int Users, int? MaxPolicies, int? IncludedUsers, AnalysisFrequency AnalysisFrequency,
    PlanPrice? Price, decimal? FounderPrice, DateOnly? FounderUntil, int OverLimitMonths, bool Warning, PlanTier SuggestedTier,
    string SuggestedName, IReadOnlyList<PlanMonthDto> History);

public static class PlanStatus
{
    public static TenantPlanDto Build(Tenant t, PlanCatalog catalog, PlanCounts now, IEnumerable<PlanUsage> history, DateTimeOffset at)
    {
        var today = DateOnly.FromDateTime(AppClock.ToBrazil(at));
        var month = new DateOnly(today.Year, today.Month, 1);
        var plan = t.Plan is { } tier ? catalog.Get(tier) : null;

        // Historico: snapshots dos meses anteriores + o mes atual ao vivo (o maior entre os dois).
        var months = history.Where(h => h.TenantId == t.Id && h.Month < month)
            .Select(h => (h.Month, h.ActivePolicies, h.Users)).ToList();
        var current = history.FirstOrDefault(h => h.TenantId == t.Id && h.Month == month);
        months.Add((month, Math.Max(now.ActivePolicies, current?.ActivePolicies ?? 0), Math.Max(now.Users, current?.Users ?? 0)));
        months = months.OrderBy(m => m.Month).TakeLast(6).ToList();

        bool Over(int policies) => plan?.MaxPolicies is { } max && policies > max;
        var streak = 0;
        var expected = month;
        foreach (var m in months.AsEnumerable().Reverse())
        {
            if (m.Month != expected || !Over(m.ActivePolicies))
            {
                break;
            }

            streak++;
            expected = expected.AddMonths(-1);
        }

        // Sugestao pelo maior numero do mes (o mesmo que conta para o aviso).
        var suggested = catalog.FitByPolicies(months[^1].ActivePolicies);
        var trialLeft = t.Status == TenantStatus.Trial && t.TrialEndsAt is { } end ? Math.Max(0, (int)Math.Ceiling((end - at).TotalDays)) : (int?)null;
        var founder = t.FounderPriceOn(today);
        var peak = months[^1]; // mes atual: o maior entre agora e o retrato do mes
        var price = t.Plan is { } p2 ? catalog.Quote(p2, peak.Users, p2 == catalog.FounderTier || founder is not null ? founder : null) : null;

        return new TenantPlanDto(t.Plan, plan?.Name, t.BillingCycle, t.Status, t.InTrial(at), t.TrialExpired(at), t.TrialEndsAt, trialLeft,
            peak.ActivePolicies, peak.Users, plan?.MaxPolicies, plan?.IncludedUsers,
            t.InTrial(at) || plan is null ? AnalysisFrequency.Weekly : plan.AnalysisFrequency,
            price, t.FounderPrice, t.FounderUntil, streak, plan is not null && streak >= catalog.OverLimitMonths, suggested, catalog.Get(suggested).Name,
            months.Select(m => new PlanMonthDto(m.Month, m.ActivePolicies, m.Users, Over(m.ActivePolicies))).ToList());
    }
}

/// <summary>Frequencia da analise com IA conforme o plano da corretora atual.</summary>
public sealed class PlanGate(ITenantContext tenant, ITenantRepository tenants, PlanCatalogProvider catalog, TimeProvider time)
{
    public async Task<AnalysisFrequency> AnalysisFrequencyAsync(CancellationToken ct = default)
    {
        if (tenant.TenantId is not { } id || await tenants.GetByIdAsync(id, ct) is not { } t || t.InTrial(time.GetUtcNow()) || t.Plan is not { } tier)
        {
            return AnalysisFrequency.Weekly;
        }

        return (await catalog.GetAsync(ct)).Get(tier).AnalysisFrequency;
    }
}

// ---------- Catalogo (area da Vitta) ----------

public sealed record PlanCatalogDto(PlanCatalog Catalog, IReadOnlyList<PlanModuleDto> Modules, bool Customized);

public sealed record GetPlanCatalogQuery : IQuery<PlanCatalogDto>;

public sealed class GetPlanCatalogHandler(IPlatformSettingsRepository settings) : IQueryHandler<GetPlanCatalogQuery, PlanCatalogDto>
{
    public async ValueTask<PlanCatalogDto> Handle(GetPlanCatalogQuery q, CancellationToken ct)
    {
        var s = await settings.GetAsync(ct);
        return new PlanCatalogDto(s?.Plans ?? PlanCatalog.Default, ModuleList(), s?.PlanCatalog is not null);
    }

    internal static IReadOnlyList<PlanModuleDto> ModuleList() => TenantModules.All.Select(m => new PlanModuleDto(m, TenantModules.Label(m))).ToList();
}

public sealed record SavePlanCatalogCommand(PlanCatalog Catalog) : ICommand<Result>;

public sealed class SavePlanCatalogHandler(IPlatformSettingsRepository settings, AuditLog audit, IUnitOfWork uow) : ICommandHandler<SavePlanCatalogCommand, Result>
{
    public async ValueTask<Result> Handle(SavePlanCatalogCommand c, CancellationToken ct)
    {
        var current = await settings.GetAsync(ct);
        var s = current ?? PlatformSettings.CreateDefault();
        if (s.SetPlans(c.Catalog) is { IsFailure: true } invalid)
        {
            return invalid;
        }

        if (current is null)
        {
            settings.Add(s);
        }

        audit.Write("plans.update", null, string.Join("; ", s.Plans.Plans.Select(p => $"{p.Name} R$ {p.MonthlyPrice:0.##}")));
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Plano da corretora (area da Vitta) ----------

/// <param name="TrialEndsAt">Fim do teste gratis (so vale com a corretora em teste).</param>
/// <param name="Founder">Preco de fundador: nulo = sem; com valor e <paramref name="FounderUntil"/> (nulo = meses das regras a partir de hoje).</param>
/// <param name="ApplyModules">Liberar os modulos do plano (padrao). Falso = mantem os modulos atuais.</param>
public sealed record UpdateTenantPlanCommand(
    Guid TenantId, PlanTier Tier, BillingCycle Cycle, DateTimeOffset? TrialEndsAt, decimal? Founder, DateOnly? FounderUntil, bool ApplyModules = true)
    : ICommand<Result>;

public sealed class UpdateTenantPlanHandler(ITenantRepository tenants, PlanCatalogProvider catalogs, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<UpdateTenantPlanCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateTenantPlanCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.TenantId, ct) is not { } t)
        {
            return TenantErrors.NotFound(c.TenantId);
        }

        if (!Enum.IsDefined(c.Tier) || !Enum.IsDefined(c.Cycle))
        {
            return Error.Validation("Plans.InvalidTier", "Plano ou ciclo inválido.");
        }

        var catalog = await catalogs.GetAsync(ct);
        var plan = catalog.Get(c.Tier);
        if (c.ApplyModules)
        {
            t.SetPlan(c.Tier, c.Cycle, plan.Modules);
        }
        else
        {
            t.SetPlan(c.Tier, c.Cycle, t.Modules);
        }

        t.SetTrialEnd(t.Status == TenantStatus.Trial ? c.TrialEndsAt ?? t.TrialEndsAt : c.TrialEndsAt);
        var today = DateOnly.FromDateTime(AppClock.ToBrazil(time.GetUtcNow()));
        DateOnly? until = c.Founder is null ? null : c.FounderUntil ?? today.AddMonths(catalog.FounderMonths);
        if (t.SetFounder(c.Founder, until) is { IsFailure: true } badFounder)
        {
            return badFounder;
        }

        audit.Write("tenant.plan", t.Id, $"{plan.Name}, {(c.Cycle == BillingCycle.Annual ? "anual" : "mensal")}"
            + (c.Founder is { } f ? $", fundador R$ {f:0.##} até {until:dd/MM/yyyy}" : string.Empty));
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetTenantPlanQuery(Guid TenantId) : IQuery<Result<TenantPlanDto>>;

public sealed class GetTenantPlanHandler(ITenantRepository tenants, PlanCatalogProvider catalogs, IPlatformQueries queries, IPlanUsageRepository usage, TimeProvider time)
    : IQueryHandler<GetTenantPlanQuery, Result<TenantPlanDto>>
{
    public async ValueTask<Result<TenantPlanDto>> Handle(GetTenantPlanQuery q, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(q.TenantId, ct) is not { } t)
        {
            return TenantErrors.NotFound(q.TenantId);
        }

        var now = time.GetUtcNow();
        var counts = (await queries.PlanCountsAsync(t.Id, ct)).GetValueOrDefault(t.Id) ?? new PlanCounts(0, 0);
        var history = await usage.ListAsync(t.Id, FromMonth(now), ct);
        return PlanStatus.Build(t, await catalogs.GetAsync(ct), counts, history, now);
    }

    internal static DateOnly FromMonth(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(AppClock.ToBrazil(now));
        return new DateOnly(today.Year, today.Month, 1).AddMonths(-6);
    }
}

// ---------- Meu plano (corretora) ----------

/// <summary>Um plano do catalogo com o preco calculado para a equipe atual da corretora.</summary>
public sealed record PlanOptionDto(PlanDefinition Plan, PlanPrice Price, IReadOnlyList<string> ModuleLabels, bool Current, bool Suggested);

public sealed record MyPlanDto(
    TenantPlanDto Status, IReadOnlyList<PlanOptionDto> Options, int AnnualMonthsCharged, int TrialDays, IReadOnlyList<string> ModuleLabels);

public sealed record GetMyPlanQuery : IQuery<Result<MyPlanDto>>;

public sealed class GetMyPlanHandler(ITenantContext tenant, ISender sender, PlanCatalogProvider catalogs, ITenantRepository tenants, TimeProvider time)
    : IQueryHandler<GetMyPlanQuery, Result<MyPlanDto>>
{
    public async ValueTask<Result<MyPlanDto>> Handle(GetMyPlanQuery q, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id)
        {
            return Error.Forbidden("Plan.NoTenant", "Só corretoras têm plano.");
        }

        var status = await sender.Send(new GetTenantPlanQuery(id), ct);
        if (status.IsFailure)
        {
            return status.Error;
        }

        var catalog = await catalogs.GetAsync(ct);
        var t = (await tenants.GetByIdAsync(id, ct))!;
        var today = DateOnly.FromDateTime(AppClock.ToBrazil(time.GetUtcNow()));
        var founder = t.FounderPriceOn(today);
        var s = status.Value;
        var options = catalog.Plans.OrderBy(p => p.Tier)
            .Select(p => new PlanOptionDto(p, catalog.Quote(p.Tier, Math.Max(1, s.Users), p.Tier == s.Tier ? founder : null),
                p.Modules.Select(TenantModules.Label).ToList(), p.Tier == s.Tier, p.Tier == s.SuggestedTier && s.Warning))
            .ToList();
        var labels = ModuleGate.Enabled(t, time.GetUtcNow()).Select(TenantModules.Label).ToList();
        return new MyPlanDto(s, options, catalog.AnnualMonthsCharged, catalog.TrialDays, labels);
    }
}

// ---------- Retrato mensal (agendador) ----------

/// <summary>Grava o porte do mes de cada corretora (maior numero visto). Roda algumas vezes por dia.</summary>
public sealed record RecordPlanUsageCommand : ICommand<int>;

public sealed class RecordPlanUsageHandler(ITenantRepository tenants, IPlatformQueries queries, IPlanUsageRepository usage, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<RecordPlanUsageCommand, int>
{
    public async ValueTask<int> Handle(RecordPlanUsageCommand c, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(AppClock.ToBrazil(time.GetUtcNow()));
        var month = new DateOnly(today.Year, today.Month, 1);
        var counts = await queries.PlanCountsAsync(null, ct);
        var active = (await tenants.ListAsync(ct)).Where(t => t.Status != TenantStatus.Suspended).Select(t => t.Id).ToHashSet();
        var n = 0;
        foreach (var (tenantId, count) in counts.Where(x => active.Contains(x.Key)))
        {
            var row = await usage.GetAsync(tenantId, month, ct);
            if (row is null)
            {
                row = PlanUsage.Create(tenantId, month);
                usage.Add(row);
            }

            row.Raise(count.ActivePolicies, count.Users);
            n++;
        }

        await uow.SaveChangesAsync(ct);
        return n;
    }
}
