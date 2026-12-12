using Microsoft.EntityFrameworkCore;
using Vitta.Application.Features.Portfolio;
using Vitta.Persistence.Context;

namespace Vitta.Persistence.Queries;

internal sealed class OccurrenceQueries(VittaDbContext db) : IOccurrenceQueries
{
    public async Task<IReadOnlyList<PortfolioOccurrenceDto>> ListByClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var cpf = await db.Clients.AsNoTracking().Where(c => c.Id == clientId).Select(c => c.Cpf).FirstOrDefaultAsync(ct);
        if (cpf is null)
        {
            return [];
        }

        var digits = cpf.Value;
        var list = await db.PortfolioOccurrences.AsNoTracking()
            .Where(o => o.ClientId == clientId || (o.ClientId == null && o.HolderCpf == digits))
            .ToListAsync(ct);
        var insurers = await db.Insurers.AsNoTracking().ToDictionaryAsync(i => i.Id, i => i.Name, ct);
        return list
            .OrderByDescending(o => o.ReferenceMonth).ThenByDescending(o => o.CreatedAt)
            .Select(o => PortfolioOccurrenceDto.From(o, o.InsurerId is { } id ? insurers.GetValueOrDefault(id) : null))
            .ToList();
    }

    public async Task<PortfolioOccurrenceDto?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var o = await db.PortfolioOccurrences.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (o is null)
        {
            return null;
        }

        var insurer = o.InsurerId is { } iid ? await db.Insurers.AsNoTracking().Where(i => i.Id == iid).Select(i => i.Name).FirstOrDefaultAsync(ct) : null;
        return PortfolioOccurrenceDto.From(o, insurer);
    }
}
