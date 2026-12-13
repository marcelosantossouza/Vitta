using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Common;
using Vitta.Domain.Imports;
using Vitta.Domain.Platform;
using Vitta.Domain.Policies;
using Vitta.Domain.Users;
using Vitta.Persistence.Context;

namespace Vitta.Persistence.Repositories;

internal sealed class PlatformSettingsRepository(VittaDbContext db) : IPlatformSettingsRepository
{
    public Task<PlatformSettings?> GetAsync(CancellationToken ct = default) => db.PlatformSettings.FirstOrDefaultAsync(s => s.Id == PlatformSettings.SingletonId, ct);
    public void Add(PlatformSettings settings) => db.PlatformSettings.Add(settings);
}

internal sealed class PlanUsageRepository(VittaDbContext db) : IPlanUsageRepository
{
    public Task<PlanUsage?> GetAsync(Guid tenantId, DateOnly month, CancellationToken ct = default) =>
        db.PlanUsages.FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Month == month, ct);

    public async Task<IReadOnlyList<PlanUsage>> ListAsync(Guid? tenantId, DateOnly fromMonth, CancellationToken ct = default)
    {
        var q = db.PlanUsages.AsNoTracking().Where(u => u.Month >= fromMonth);
        if (tenantId is { } id)
        {
            q = q.Where(u => u.TenantId == id);
        }

        return await q.OrderBy(u => u.Month).ToListAsync(ct);
    }

    public void Add(PlanUsage usage) => db.PlanUsages.Add(usage);
}

internal sealed class ProposalRepository(VittaDbContext db) : Application.Features.Platform.IProposalRepository
{
    public Task<Proposal?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Proposals.FirstOrDefaultAsync(p => p.Id == id, ct);
    public Task<Proposal?> GetByTokenAsync(string token, CancellationToken ct = default) => db.Proposals.FirstOrDefaultAsync(p => p.Token == token, ct);

    public async Task<IReadOnlyList<Proposal>> ListAsync(CancellationToken ct = default) =>
        (await db.Proposals.AsNoTracking().ToListAsync(ct)).OrderByDescending(p => p.CreatedAt).ToList();

    public Task<int> CountInYearAsync(int year, CancellationToken ct = default) =>
        db.Proposals.CountAsync(p => p.Number.StartsWith(year + "-"), ct);

    public void Add(Proposal proposal) => db.Proposals.Add(proposal);
}

internal sealed class BillingRepository(VittaDbContext db) : Application.Features.Platform.IBillingRepository
{
    public Task<Subscription?> GetSubscriptionAsync(Guid tenantId, CancellationToken ct = default) =>
        db.Subscriptions.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

    public async Task<Subscription?> FindSubscriptionAsync(string? externalId, string? customerId, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(externalId) && await db.Subscriptions.FirstOrDefaultAsync(s => s.ExternalId == externalId, ct) is { } byId)
        {
            return byId;
        }

        return string.IsNullOrEmpty(customerId) ? null : await db.Subscriptions.FirstOrDefaultAsync(s => s.CustomerId == customerId, ct);
    }

    public async Task<IReadOnlyList<Subscription>> ListSubscriptionsAsync(CancellationToken ct = default) =>
        await db.Subscriptions.AsNoTracking().ToListAsync(ct);

    public Task<Invoice?> GetInvoiceAsync(string externalId, CancellationToken ct = default) =>
        db.Invoices.FirstOrDefaultAsync(i => i.ExternalId == externalId, ct);

    public Task<Invoice?> GetInvoiceByIdAsync(Guid id, CancellationToken ct = default) => db.Invoices.FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task<IReadOnlyList<Invoice>> ListInvoicesAsync(Guid? tenantId, CancellationToken ct = default)
    {
        var q = db.Invoices.AsNoTracking();
        if (tenantId is { } id)
        {
            q = q.Where(i => i.TenantId == id);
        }

        // Ordena em memoria (Sqlite nao ordena DateOnly/DateTimeOffset de forma confiavel).
        return (await q.ToListAsync(ct)).OrderByDescending(i => i.DueDate).ThenByDescending(i => i.CreatedAt).ToList();
    }

    public void Add(Subscription subscription) => db.Subscriptions.Add(subscription);
    public void Add(Invoice invoice) => db.Invoices.Add(invoice);
}

internal sealed class AuditRepository(VittaDbContext db) : IAuditRepository
{
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(Guid? tenantId, int take, CancellationToken ct = default)
    {
        var q = db.AuditEntries.AsNoTracking();
        if (tenantId is { } id)
        {
            q = q.Where(a => a.TenantId == id);
        }

        return await q.OrderByDescending(a => a.CreatedAt).Take(take).ToListAsync(ct);
    }
}

internal sealed class AnnouncementRepository(VittaDbContext db) : IAnnouncementRepository
{
    public Task<Announcement?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Announcements.FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<Announcement>> ListAsync(int take, CancellationToken ct = default) =>
        await db.Announcements.AsNoTracking().OrderByDescending(a => a.CreatedAt).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<Announcement>> ListVisibleAsync(DateTimeOffset now, CancellationToken ct = default) =>
        (await db.Announcements.AsNoTracking().Where(a => a.ShowInApp).ToListAsync(ct))
            .Where(a => a.IsVisible(now)).OrderByDescending(a => a.CreatedAt).ToList();

    public void Add(Announcement announcement) => db.Announcements.Add(announcement);
}

internal sealed class LibraryTemplateRepository(VittaDbContext db) : ILibraryTemplateRepository
{
    public Task<LibraryTemplate?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.LibraryTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<LibraryTemplate>> ListAsync(ImportTemplateKind? kind, bool includeInactive, CancellationToken ct = default)
    {
        var q = db.LibraryTemplates.AsNoTracking();
        if (kind is { } k)
        {
            q = q.Where(t => t.Kind == k);
        }

        if (!includeInactive)
        {
            q = q.Where(t => t.IsActive);
        }

        return (await q.ToListAsync(ct)).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<bool> NameExistsAsync(ImportTemplateKind kind, string name, Guid? exceptId, CancellationToken ct = default)
    {
        var target = TextNormalizer.ForSearch(name);
        var names = await db.LibraryTemplates.AsNoTracking().Where(t => t.Kind == kind && (exceptId == null || t.Id != exceptId)).Select(t => t.Name).ToListAsync(ct);
        return names.Any(n => TextNormalizer.ForSearch(n) == target);
    }

    public void Add(LibraryTemplate template) => db.LibraryTemplates.Add(template);
    public void Remove(LibraryTemplate template) => db.LibraryTemplates.Remove(template);
}

/// <summary>Grava o contador num escopo proprio (contexto separado): nao mistura com o que o caso de uso ainda vai salvar.</summary>
internal sealed class UsageRecorder(IServiceScopeFactory scopes, ITenantContext tenant, TimeProvider time, ILogger<UsageRecorder> logger) : IUsageRecorder
{
    public async Task RecordAsync(string metric, long count = 1, long inputTokens = 0, long outputTokens = 0, CancellationToken ct = default)
    {
        try
        {
            var tenantId = tenant.TenantId;
            var today = DateOnly.FromDateTime(Application.Common.AppClock.ToBrazil(time.GetUtcNow()));
            var month = new DateOnly(today.Year, today.Month, 1);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<VittaDbContext>();
            var counter = await db.UsageCounters.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Month == month && c.Metric == metric, ct);
            if (counter is null)
            {
                counter = UsageCounter.Create(tenantId, month, metric);
                db.UsageCounters.Add(counter);
            }

            counter.Add(count, inputTokens, outputTokens);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Nao foi possivel registrar o uso {Metric}", metric);
        }
    }
}

/// <summary>Consultas que cruzam corretoras (IgnoreQueryFilters), sempre agregadas: nada de dados de clientes.</summary>
internal sealed class PlatformQueries(VittaDbContext db) : IPlatformQueries, IPlatformAiQueries, IPlatformSocialQueries
{
    public async Task<IReadOnlyList<UsageRow>> UsageAsync(DateOnly fromMonth, Guid? tenantId, CancellationToken ct = default)
    {
        var q = db.UsageCounters.AsNoTracking().Where(c => c.Month >= fromMonth);
        if (tenantId is { } id)
        {
            q = q.Where(c => c.TenantId == id);
        }

        return await q.Select(c => new UsageRow(c.TenantId, c.Month, c.Metric, c.Count, c.InputTokens, c.OutputTokens)).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, TenantActivity>> ActivityAsync(DateTimeOffset since, CancellationToken ct = default)
    {
        var imports = await Count(db.PortfolioImports.IgnoreQueryFilters().Where(i => i.CreatedAt >= since).Select(i => i.TenantId), ct);
        var policies = await Count(db.Policies.IgnoreQueryFilters().Where(p => p.CreatedAt >= since).Select(p => p.TenantId), ct);
        var analyses = await Count(db.PortfolioAnalyses.IgnoreQueryFilters().Where(a => a.CreatedAt >= since).Select(a => a.TenantId), ct);
        var posts = await Count(db.SocialPosts.IgnoreQueryFilters().Where(p => p.CreatedAt >= since && p.GeneratedBy != null).Select(p => p.TenantId), ct);
        return imports.Keys.Union(policies.Keys).Union(analyses.Keys).Union(posts.Keys).ToDictionary(id => id, id => new TenantActivity(
            imports.GetValueOrDefault(id), policies.GetValueOrDefault(id), analyses.GetValueOrDefault(id), posts.GetValueOrDefault(id)));
    }

    private static async Task<Dictionary<Guid, int>> Count(IQueryable<Guid> tenantIds, CancellationToken ct) =>
        (await tenantIds.ToListAsync(ct)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());

    public async Task<IReadOnlyDictionary<Guid, string>> HostsAsync(CancellationToken ct = default) =>
        await db.BrokerSites.IgnoreQueryFilters().AsNoTracking().Where(s => s.Host != null).ToDictionaryAsync(s => s.TenantId, s => s.Host!, ct);

    public async Task<IReadOnlyList<TenantAdminContact>> AdminContactsAsync(CancellationToken ct = default)
    {
        var primary = await db.Tenants.AsNoTracking().Where(t => t.PrimaryAdminUserId != null).ToDictionaryAsync(t => t.Id, t => t.PrimaryAdminUserId, ct);
        var admins = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId != null && u.IsActive && u.Role == UserRole.Admin)
            .Select(u => new { u.Id, TenantId = u.TenantId!.Value, u.Name, u.Email, u.Phone, u.CreatedAt })
            .ToListAsync(ct);
        return admins.OrderBy(a => a.CreatedAt)
            .Select(a => new TenantAdminContact(a.TenantId, a.Id, a.Name, a.Email, a.Phone, primary.GetValueOrDefault(a.TenantId) == a.Id))
            .ToList();
    }

    public async Task<TenantBookNumbers> BookNumbersAsync(Guid tenantId, CancellationToken ct = default)
    {
        var clients = await db.Clients.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenantId, ct);
        var policies = await db.Policies.IgnoreQueryFilters().CountAsync(p => p.TenantId == tenantId, ct);
        var active = await db.Policies.IgnoreQueryFilters().CountAsync(p => p.TenantId == tenantId && p.Status == PolicyStatus.Active, ct);
        var prospects = await db.Prospects.IgnoreQueryFilters().CountAsync(p => p.TenantId == tenantId, ct);
        var imports = await db.PortfolioImports.IgnoreQueryFilters().Where(i => i.TenantId == tenantId).Select(i => i.CreatedAt).ToListAsync(ct);
        return new TenantBookNumbers(clients, active, policies, prospects, imports.Count, imports.Count == 0 ? null : imports.Max());
    }

    public async Task<IReadOnlyDictionary<Guid, PlanCounts>> PlanCountsAsync(Guid? tenantId = null, CancellationToken ct = default)
    {
        var policies = db.Policies.IgnoreQueryFilters().Where(p => p.Status == PolicyStatus.Active);
        var users = db.Users.IgnoreQueryFilters().Where(u => u.IsActive && u.TenantId != null);
        var tenants = db.Tenants.AsNoTracking();
        if (tenantId is { } id)
        {
            policies = policies.Where(p => p.TenantId == id);
            users = users.Where(u => u.TenantId == id);
            tenants = tenants.Where(t => t.Id == id);
        }

        var byPolicies = await policies.GroupBy(p => p.TenantId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var byUsers = await users.GroupBy(u => u.TenantId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var ids = await tenants.Select(t => t.Id).ToListAsync(ct);
        return ids.ToDictionary(t => t, t => new PlanCounts(byPolicies.GetValueOrDefault(t), byUsers.GetValueOrDefault(t)));
    }

    public async Task<TenantSetupStatus> SetupAsync(Guid tenantId, CancellationToken ct = default)
    {
        var insurers = await db.PortfolioImports.IgnoreQueryFilters().Where(i => i.TenantId == tenantId).Select(i => i.InsurerId).Distinct().CountAsync(ct);
        var templates = await db.ImportTemplates.IgnoreQueryFilters().CountAsync(t => t.TenantId == tenantId, ct);
        var site = await db.BrokerSites.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        var notifications = await db.NotificationSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        var social = await db.SocialAccounts.IgnoreQueryFilters().CountAsync(a => a.TenantId == tenantId, ct);
        var lead = await db.LeadCaptureSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        return new TenantSetupStatus(insurers, templates, site?.Enabled ?? false, !string.IsNullOrWhiteSpace(site?.Susep),
            notifications?.Recipients.Count ?? 0, social, lead?.Enabled ?? false);
    }

    public async Task<IReadOnlyList<TenantAiOverride>> ListOverridesAsync(CancellationToken ct = default) =>
        await db.AiSettings.IgnoreQueryFilters().AsNoTracking()
            .Select(s => new TenantAiOverride(s.TenantId, s.Provider, s.Model, s.Effort)).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<string, int>> ConnectedByChannelAsync(CancellationToken ct = default) =>
        (await db.SocialAccounts.IgnoreQueryFilters().AsNoTracking().Select(a => a.Channel).ToListAsync(ct))
            .GroupBy(c => c.ToString()).ToDictionary(g => g.Key, g => g.Count());
}
