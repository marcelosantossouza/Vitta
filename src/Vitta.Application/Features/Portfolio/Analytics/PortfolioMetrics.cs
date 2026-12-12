using Vitta.Domain.Policies;
using Vitta.Domain.Portfolio;

namespace Vitta.Application.Features.Portfolio.Analytics;

// Numeros da carteira calculados pelo sistema a partir dos retratos mensais das importacoes e das ocorrencias.
// Usados na analise com IA (a IA so comenta) e no Dashboard da carteira.

/// <summary>Importacao com linhas e mudancas, do jeito que as metricas precisam.</summary>
public sealed record AnalyticsImport(Guid Id, Guid InsurerId, DateOnly Month, IReadOnlyList<PortfolioRow> Rows, IReadOnlyList<PortfolioChange> Changes);

/// <param name="ClientIdsByCpf">Clientes cadastrados (CPF so digitos -> id), para os links das listas.</param>
public sealed record AnalyticsData(
    IReadOnlyList<AnalyticsImport> Imports, IReadOnlyList<PortfolioOccurrence> Occurrences, IReadOnlyDictionary<Guid, string> Insurers,
    IReadOnlyDictionary<string, Guid> ClientIdsByCpf);

/// <summary>Carrega tudo o que as metricas usam (implementado na Persistence).</summary>
public interface IPortfolioAnalyticsSource
{
    Task<AnalyticsData> LoadAsync(CancellationToken ct = default);
}

/// <summary>Um mes da carteira (seguradoras sem importacao no mes repetem a ultima, por ate 2 meses).</summary>
/// <param name="Commission">Nulo quando nenhuma planilha do mes traz comissao nem %.</param>
/// <param name="AverageTicket">Premio medio por apolice.</param>
/// <param name="LeftLoss">Saidas explicadas como perda.</param>
/// <param name="LeftDeferred">Saidas explicadas como adiamento (a receita volta).</param>
/// <param name="LostCommission">Comissao das saidas de perda (e das sem explicacao), pelo mes anterior.</param>
/// <param name="CarriedInsurers">Seguradoras sem importacao neste mes (valem os numeros da anterior).</param>
public sealed record MonthPointDto(
    DateOnly Month, int Policies, int Clients, decimal Premium, decimal? Commission, decimal AverageTicket,
    int Entered, int Left, int LeftLoss, int LeftDeferred, int LeftUnexplained,
    decimal EnteredCommission, decimal LostCommission, decimal DeferredCommission, decimal UnexplainedCommission,
    IReadOnlyList<string> CarriedInsurers);

/// <param name="Category">Nula = saida sem explicacao.</param>
public sealed record ExitGroupDto(OccurrenceCategory? Category, OccurrenceImpact? Impact, int Count, decimal Commission);

/// <param name="Expected">Receita esperada dos adiamentos que voltam no mes (soma dos valores informados).</param>
/// <param name="WithoutValue">Adiamentos que voltam no mes sem valor informado.</param>
/// <param name="Projected">Comissao do mes atual + o que volta.</param>
public sealed record NextMonthDto(DateOnly Month, int Returning, decimal Expected, int WithoutValue, decimal? Projected, IReadOnlyList<DeferralDto> Items);

public sealed record DeferralDto(string HolderName, Guid? ClientId, OccurrenceCategory Category, DateOnly? ExpectedReturnMonth, decimal? ExpectedRevenue, string? ReplacementPolicyNumber);

public sealed record ShareDto(string Label, Guid? Id, int Policies, decimal Premium, decimal? Commission, decimal Percent);

/// <param name="Value">Comissao do mes (ou premio, quando as planilhas nao trazem comissao).</param>
public sealed record ClientRankDto(string Name, Guid? ClientId, int Policies, decimal Premium, decimal? Commission, decimal Value);

public sealed record PolicyRankDto(string HolderName, Guid? ClientId, string PolicyId, string InsurerName, string? ProductName, DateOnly StartDate, decimal? Premium);

public sealed record AnniversaryDto(string HolderName, Guid? ClientId, string PolicyId, string InsurerName, DateOnly StartDate, DateOnly Date, int Years, decimal? Premium);

/// <param name="RankedBy">"commission" ou "premium" (qual valor ordenou as listas de clientes e a concentracao).</param>
public sealed record PortfolioMetricsDto(
    Guid? InsurerId, int Months, DateOnly? CurrentMonth, MonthPointDto? Current, MonthPointDto? Previous,
    IReadOnlyList<MonthPointDto> Series, IReadOnlyList<ExitGroupDto> ExitsByCategory, NextMonthDto? NextMonth,
    IReadOnlyList<ShareDto> ByInsurer, IReadOnlyList<ShareDto> ByProduct,
    IReadOnlyList<ClientRankDto> TopClients, IReadOnlyList<ClientRankDto> BottomClients,
    IReadOnlyList<PolicyRankDto> Oldest, IReadOnlyList<PolicyRankDto> Newest, IReadOnlyList<AnniversaryDto> Anniversaries, string RankedBy)
{
    public bool HasData => Current is not null;
}

public static class PortfolioMetricsCalculator
{
    public const int TopCount = 5;
    public const int AnniversaryDays = 30;
    /// <summary>Seguradora sem importacao no mes: repete a ultima por ate 2 meses; depois some da carteira.</summary>
    public const int MaxCarryMonths = 2;
    private const int MaxProducts = 8;

    private sealed record Row(PortfolioRow Data, Guid InsurerId)
    {
        public decimal Premium => Data.MonthlyPremium ?? 0;
        public decimal? Commission => Data.CommissionAmount ?? Policy.CommissionOf(Data.MonthlyPremium ?? 0, PolicyCarrierSync.RateOf(Data));
        public string ClientKey => Data.HolderCpf ?? "N:" + Data.HolderName.Trim().ToUpperInvariant();
    }

    public static PortfolioMetricsDto Compute(AnalyticsData data, Guid? insurerId, int months, DateOnly today)
    {
        months = Math.Clamp(months, 1, 24);
        var imports = data.Imports.Where(i => insurerId is null || i.InsurerId == insurerId).ToList();
        var occurrences = data.Occurrences.Where(o => insurerId is null || o.InsurerId == insurerId).ToList();
        string Insurer(Guid id) => data.Insurers.GetValueOrDefault(id, "?");
        Guid? ClientOf(string? cpf) => cpf is not null && data.ClientIdsByCpf.TryGetValue(cpf, out var id) ? id : null;

        if (imports.Count == 0)
        {
            return new PortfolioMetricsDto(insurerId, months, null, null, null, [], [], null, [], [], [], [], [], [], [], "premium");
        }

        // Ocorrencias de todas as saidas/mudancas (o casamento usa todas para nao ligar a mesma ocorrencia duas vezes).
        var matched = OccurrenceMatcher.Match(
            data.Imports.SelectMany(i => i.Changes.Where(c => c.Type != PortfolioChangeType.Entered)
                .Select(c => new ChangeRef(c.Id, i.InsurerId, i.Month, c.HolderCpf, c.PolicyNumber))),
            data.Occurrences);

        var latest = imports.Max(i => i.Month);
        var first = imports.Min(i => i.Month);
        var start = latest.AddMonths(-(months - 1));
        if (start < first)
        {
            start = first;
        }

        var byInsurer = imports.GroupBy(i => i.InsurerId).ToDictionary(g => g.Key, g => g.OrderBy(i => i.Month).ToList());

        // Retrato do mes: para cada seguradora, a importacao do mes ou a anterior mais recente (ate MaxCarryMonths).
        (List<Row> Rows, List<string> Carried) Snapshot(DateOnly month)
        {
            var rows = new List<Row>();
            var carried = new List<string>();
            foreach (var (id, list) in byInsurer)
            {
                var import = list.LastOrDefault(i => i.Month <= month);
                if (import is null || import.Month < month.AddMonths(-MaxCarryMonths))
                {
                    continue;
                }

                if (import.Month != month)
                {
                    carried.Add(Insurer(id));
                }

                rows.AddRange(import.Rows.Select(r => new Row(r, id)));
            }

            return (rows, carried);
        }

        // Linhas da importacao anterior da mesma seguradora (para saber quanto rendia quem saiu).
        AnalyticsImport? PreviousOf(AnalyticsImport import) =>
            byInsurer[import.InsurerId].LastOrDefault(i => i.Month < import.Month);

        static decimal CommissionOrPremium(Row r) => r.Commission ?? r.Premium;

        decimal ValueOfChange(PortfolioChange c, AnalyticsImport? source)
        {
            if (source is null)
            {
                return 0;
            }

            var rows = source.Rows.Select(r => new Row(r, source.InsurerId)).ToList();
            var byId = rows.Where(r => r.Data.DisplayId == c.PolicyNumber).ToList();
            if (byId.Count == 0 && c.HolderCpf is not null)
            {
                byId = rows.Where(r => r.Data.HolderCpf == c.HolderCpf).ToList();
            }

            return byId.Sum(CommissionOrPremium);
        }

        var exitGroups = new Dictionary<(OccurrenceCategory?, OccurrenceImpact?), (int Count, decimal Value)>();

        // countExits: so os meses da serie entram nas saidas por categoria (o mes anterior fora da serie nao).
        MonthPointDto MonthPoint(DateOnly month, bool countExits)
        {
            var (rows, carried) = Snapshot(month);
            var withCommission = rows.Where(r => r.Commission is not null).ToList();
            decimal? commission = withCommission.Count > 0 ? withCommission.Sum(r => r.Commission!.Value) : null;
            var premium = rows.Sum(r => r.Premium);
            int entered = 0, left = 0, loss = 0, deferred = 0, unexplained = 0;
            decimal enteredValue = 0, lostValue = 0, deferredValue = 0, unexplainedValue = 0;
            foreach (var import in imports.Where(i => i.Month == month))
            {
                var previous = PreviousOf(import);
                foreach (var c in import.Changes)
                {
                    if (c.Type == PortfolioChangeType.Entered)
                    {
                        entered++;
                        enteredValue += ValueOfChange(c, import);
                        continue;
                    }

                    if (c.Type != PortfolioChangeType.Left)
                    {
                        continue;
                    }

                    left++;
                    var value = ValueOfChange(c, previous);
                    var o = matched.GetValueOrDefault(c.Id);
                    if (o is null)
                    {
                        unexplained++;
                        unexplainedValue += value;
                    }
                    else if (o.Impact == OccurrenceImpact.Deferral)
                    {
                        deferred++;
                        deferredValue += value;
                    }
                    else
                    {
                        loss++;
                        lostValue += value;
                    }

                    if (countExits)
                    {
                        var key = (o?.Category, o?.Impact);
                        var sum = exitGroups.GetValueOrDefault(key);
                        exitGroups[key] = (sum.Count + 1, sum.Value + value);
                    }
                }
            }

            return new MonthPointDto(month, rows.Count, rows.Select(r => r.ClientKey).Distinct().Count(), premium, commission,
                rows.Count > 0 ? Math.Round(premium / rows.Count, 2) : 0,
                entered, left, loss, deferred, unexplained, enteredValue, lostValue, deferredValue, unexplainedValue, carried.Order().ToList());
        }

        var series = new List<MonthPointDto>();
        for (var m = start; m <= latest; m = m.AddMonths(1))
        {
            series.Add(MonthPoint(m, countExits: true));
        }

        var currentPoint = series[^1];
        var previousPoint = series.Count > 1 ? series[^2] : latest.AddMonths(-1) >= first ? MonthPoint(latest.AddMonths(-1), countExits: false) : null;

        var (currentRows, _) = Snapshot(latest);
        var useCommission = currentRows.Any(r => r.Commission is not null);
        decimal ValueOf(Row r) => useCommission ? r.Commission ?? 0 : r.Premium;
        var total = currentRows.Sum(ValueOf);

        ShareDto Share(string label, Guid? id, IReadOnlyCollection<Row> rows)
        {
            var withCommission = rows.Where(r => r.Commission is not null).ToList();
            return new ShareDto(label, id, rows.Count, rows.Sum(r => r.Premium),
                withCommission.Count > 0 ? withCommission.Sum(r => r.Commission!.Value) : null,
                total > 0 ? Math.Round(rows.Sum(ValueOf) / total * 100m, 1) : 0);
        }

        var insurerShares = currentRows.GroupBy(r => r.InsurerId)
            .Select(g => Share(Insurer(g.Key), g.Key, g.ToList()))
            .OrderByDescending(s => useCommission ? s.Commission ?? 0 : s.Premium).ToList();

        var productGroups = currentRows.GroupBy(r => string.IsNullOrWhiteSpace(r.Data.ProductName) ? "Não informado" : r.Data.ProductName!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, Rows: g.ToList()))
            .OrderByDescending(g => g.Rows.Sum(ValueOf)).ToList();
        var productShares = productGroups.Take(MaxProducts).Select(g => Share(g.Key, null, g.Rows)).ToList();
        if (productGroups.Count > MaxProducts)
        {
            productShares.Add(Share("Outros", null, productGroups.Skip(MaxProducts).SelectMany(g => g.Rows).ToList()));
        }

        var clients = currentRows.GroupBy(r => r.ClientKey)
            .Select(g =>
            {
                var withCommission = g.Where(r => r.Commission is not null).ToList();
                var sample = g.First().Data;
                return new ClientRankDto(sample.HolderName, ClientOf(sample.HolderCpf), g.Count(), g.Sum(r => r.Premium),
                    withCommission.Count > 0 ? withCommission.Sum(r => r.Commission!.Value) : null, g.Sum(ValueOf));
            })
            .ToList();
        var top = clients.OrderByDescending(c => c.Value).ThenBy(c => c.Name).Take(TopCount).ToList();
        var bottom = clients.Where(c => c.Value > 0).OrderBy(c => c.Value).ThenBy(c => c.Name)
            .Where(c => !top.Contains(c)).Take(TopCount).ToList();

        PolicyRankDto Rank(Row r) => new(r.Data.HolderName, ClientOf(r.Data.HolderCpf), r.Data.DisplayId, Insurer(r.InsurerId), r.Data.ProductName,
            r.Data.StartDate!.Value, r.Data.MonthlyPremium);
        var dated = currentRows.Where(r => r.Data.StartDate is not null).ToList();
        var oldest = dated.OrderBy(r => r.Data.StartDate).ThenBy(r => r.Data.HolderName).Take(TopCount).Select(Rank).ToList();
        var newest = dated.OrderByDescending(r => r.Data.StartDate).ThenBy(r => r.Data.HolderName).Take(TopCount).Select(Rank).ToList();

        var anniversaries = dated
            .Select(r => (Row: r, Date: NextAnniversary(r.Data.StartDate!.Value, today)))
            .Where(x => x.Date <= today.AddDays(AnniversaryDays) && x.Date.Year > x.Row.Data.StartDate!.Value.Year)
            .OrderBy(x => x.Date).ThenBy(x => x.Row.Data.HolderName)
            .Select(x => new AnniversaryDto(x.Row.Data.HolderName, ClientOf(x.Row.Data.HolderCpf), x.Row.Data.DisplayId, Insurer(x.Row.InsurerId),
                x.Row.Data.StartDate!.Value, x.Date, x.Date.Year - x.Row.Data.StartDate!.Value.Year, x.Row.Data.MonthlyPremium))
            .ToList();

        var next = latest.AddMonths(1);
        var returning = occurrences
            .Where(o => o.Impact == OccurrenceImpact.Deferral && o.ExpectedReturnMonth == next)
            .OrderBy(o => o.HolderName)
            .ToList();
        var expected = returning.Sum(o => o.ExpectedRevenue ?? 0);
        var nextMonth = new NextMonthDto(next, returning.Count, expected, returning.Count(o => o.ExpectedRevenue is null),
            currentPoint.Commission is { } c0 ? c0 + expected : null,
            returning.Select(o => new DeferralDto(o.HolderName, o.ClientId ?? ClientOf(o.HolderCpf), o.Category, o.ExpectedReturnMonth, o.ExpectedRevenue,
                o.ReplacementPolicyNumber)).ToList());

        var exits = exitGroups
            .Select(kv => new ExitGroupDto(kv.Key.Item1, kv.Key.Item2, kv.Value.Count, kv.Value.Value))
            .OrderBy(g => g.Category is null ? 1 : 0).ThenByDescending(g => g.Count).ToList();

        return new PortfolioMetricsDto(insurerId, months, latest, currentPoint, previousPoint, series, exits, nextMonth,
            insurerShares, productShares, top, bottom, oldest, newest, anniversaries, useCommission ? "commission" : "premium");
    }

    /// <summary>Proximo aniversario da apolice a partir de hoje (29/02 vira 28/02 nos anos comuns).</summary>
    public static DateOnly NextAnniversary(DateOnly start, DateOnly today)
    {
        DateOnly In(int year) => new(year, start.Month, Math.Min(start.Day, DateTime.DaysInMonth(year, start.Month)));
        var date = In(today.Year);
        return date < today ? In(today.Year + 1) : date;
    }
}

/// <summary>Numeros do Dashboard da carteira. Seguradora nula = todas; periodo 6 ou 12 meses.</summary>
public sealed record GetPortfolioMetricsQuery(Guid? InsurerId, int Months) : Mediator.IQuery<PortfolioMetricsDto>;

public sealed class GetPortfolioMetricsHandler(IPortfolioAnalyticsSource source, TimeProvider time) : Mediator.IQueryHandler<GetPortfolioMetricsQuery, PortfolioMetricsDto>
{
    public async ValueTask<PortfolioMetricsDto> Handle(GetPortfolioMetricsQuery q, CancellationToken ct) =>
        PortfolioMetricsCalculator.Compute(await source.LoadAsync(ct), q.InsurerId, q.Months is 12 ? 12 : 6, Common.AppClock.Today(time));
}
