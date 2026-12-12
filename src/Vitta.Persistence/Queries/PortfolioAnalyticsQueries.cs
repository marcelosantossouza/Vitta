using Microsoft.EntityFrameworkCore;
using Vitta.Application.Features.Portfolio.Analytics;
using Vitta.Domain.Portfolio;
using Vitta.Persistence.Context;

namespace Vitta.Persistence.Queries;

/// <summary>Carrega importacoes (linhas e mudancas), ocorrencias e nomes para as metricas. Carteira de corretora: cabe em memoria.</summary>
internal sealed class PortfolioAnalyticsSource(VittaDbContext db) : IPortfolioAnalyticsSource
{
    public async Task<AnalyticsData> LoadAsync(CancellationToken ct = default)
    {
        var imports = await db.PortfolioImports.AsNoTracking()
            .Where(i => i.Status == PortfolioImportStatus.Processed)
            .Include(i => i.Rows).Include(i => i.Changes).AsSplitQuery()
            .ToListAsync(ct);
        var occurrences = await db.PortfolioOccurrences.AsNoTracking().ToListAsync(ct);
        var insurers = await db.Insurers.AsNoTracking().ToDictionaryAsync(i => i.Id, i => i.Name, ct);
        var clients = await db.Clients.AsNoTracking().Select(c => new { c.Id, c.Cpf }).ToListAsync(ct);
        return new AnalyticsData(
            imports.Select(i => new AnalyticsImport(i.Id, i.InsurerId, i.ReferenceMonth, i.Rows.Select(r => r.ToRow()).ToList(), i.Changes.ToList())).ToList(),
            occurrences,
            insurers,
            clients.GroupBy(c => c.Cpf.Value).ToDictionary(g => g.Key, g => g.First().Id));
    }
}

internal sealed class PortfolioChangeClock(VittaDbContext db) : IPortfolioChangeClock
{
    public async Task<DateTimeOffset?> LastChangeAsync(CancellationToken ct = default)
    {
        // Sem importacao nao ha o que analisar.
        var imports = await db.PortfolioImports.AsNoTracking().Select(i => i.CreatedAt).ToListAsync(ct);
        if (imports.Count == 0)
        {
            return null;
        }

        // Datas em memoria: o SQLite (dev) guarda DateTimeOffset como numero e o Max no SQL nao e portavel.
        var occurrences = await db.PortfolioOccurrences.AsNoTracking().Select(o => o.UpdatedAt ?? o.CreatedAt).ToListAsync(ct);
        var policies = await db.Policies.AsNoTracking().Select(p => p.UpdatedAt ?? p.CreatedAt).ToListAsync(ct);
        return imports.Concat(occurrences).Concat(policies).Max();
    }
}
