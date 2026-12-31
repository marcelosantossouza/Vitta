using Microsoft.EntityFrameworkCore;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Imports;
using Vitta.Domain.Contacts;
using Vitta.Domain.Insurers;
using Vitta.Domain.Referrals;
using Vitta.Domain.Policies;
using Vitta.Domain.Portfolio;
using Vitta.Domain.Prospects;
using Vitta.Domain.Settings;
using Vitta.Domain.Social;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;
using Vitta.Persistence.Context;

namespace Vitta.Persistence.Repositories;

internal sealed class ClientRepository(VittaDbContext db) : IClientRepository
{
    public Task<Client?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct);
    public Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken ct = default) => db.Clients.AnyAsync(c => c.Cpf == cpf, ct);
    public Task<bool> HasPoliciesAsync(Guid clientId, CancellationToken ct = default) => db.Policies.AnyAsync(p => p.ClientId == clientId, ct);

    public async Task<IReadOnlyDictionary<string, Guid>> IdsByCpfAsync(CancellationToken ct = default)
    {
        var all = await db.Clients.AsNoTracking().Select(c => new { c.Id, c.Cpf }).ToListAsync(ct);
        return all.ToDictionary(c => c.Cpf.Value, c => c.Id);
    }
    public async Task<IReadOnlyList<Client>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await db.Clients.Where(c => ids.Contains(c.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<Client>> ListByReferralAsync(Guid referralGroupId, CancellationToken ct = default) =>
        await db.Clients.Where(c => c.ReferralGroupId == referralGroupId).ToListAsync(ct);

    public void Add(Client client) => db.Clients.Add(client);
    public void Remove(Client client) => db.Clients.Remove(client);
}

internal sealed class ReferralGroupRepository(VittaDbContext db) : IReferralGroupRepository
{
    public Task<ReferralGroup?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.ReferralGroups.FirstOrDefaultAsync(g => g.Id == id, ct);

    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct = default) =>
        db.ReferralGroups.AnyAsync(g => g.Code == code && g.Id != exceptId, ct);

    public void Add(ReferralGroup group) => db.ReferralGroups.Add(group);
    public void Remove(ReferralGroup group) => db.ReferralGroups.Remove(group);
}

internal sealed class PolicyRepository(VittaDbContext db) : IPolicyRepository
{
    public Task<Policy?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Policies.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> NumberExistsAsync(Guid insurerId, string policyNumber, CancellationToken ct = default) =>
        db.Policies.AnyAsync(p => p.InsurerId == insurerId && p.PolicyNumber == policyNumber, ct);

    public async Task<IReadOnlyList<PolicySyncCandidate>> ListForCarrierSyncAsync(Guid insurerId, CancellationToken ct = default)
    {
        var rows = await (
            from p in db.Policies
            where p.InsurerId == insurerId
            join c in db.Clients on p.ClientId equals c.Id
            select new { Policy = p, c.Cpf }).ToListAsync(ct);
        return rows.Select(r => new PolicySyncCandidate(r.Policy, r.Cpf.Value)).ToList();
    }

    public void Add(Policy policy) => db.Policies.Add(policy);
}

internal sealed class ProspectRepository(VittaDbContext db) : IProspectRepository
{
    public Task<Prospect?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Prospects.FirstOrDefaultAsync(p => p.Id == id, ct);
    public async Task<IReadOnlyList<Prospect>> ListAllAsync(CancellationToken ct = default) => await db.Prospects.ToListAsync(ct);
    public async Task<IReadOnlyList<Prospect>> ListByImportAsync(Guid importId, CancellationToken ct = default) =>
        await db.Prospects.Where(p => p.ImportId == importId).ToListAsync(ct);
    public async Task<IReadOnlyList<Prospect>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await db.Prospects.Where(p => ids.Contains(p.Id)).ToListAsync(ct);
    public void Add(Prospect prospect) => db.Prospects.Add(prospect);
    public void Remove(Prospect prospect) => db.Prospects.Remove(prospect);
}

internal sealed class InsurerRepository(VittaDbContext db) : IInsurerRepository
{
    public async Task<IReadOnlyList<Insurer>> ListActiveAsync(CancellationToken ct = default) =>
        await db.Insurers.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.Name).ToListAsync(ct);

    public async Task<IReadOnlyList<InsurerInfo>> ListInfoAsync(bool includeInactive, CancellationToken ct = default) =>
        await db.Insurers.AsNoTracking().Where(i => includeInactive || i.IsActive).OrderBy(i => i.Name)
            .Select(i => new InsurerInfo(i.Id, i.Code, i.Name, i.IsActive, i.Logo != null, i.LogoVersion)).ToListAsync(ct);

    public Task<Insurer?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Insurers.FirstOrDefaultAsync(i => i.Id == id, ct);
    public Task<bool> CodeExistsAsync(string code, CancellationToken ct = default) => db.Insurers.AnyAsync(i => i.Code == code, ct);
    public void Add(Insurer insurer) => db.Insurers.Add(insurer);
}

internal sealed class PortfolioImportRepository(VittaDbContext db) : IPortfolioImportRepository
{
    public Task<PortfolioImport?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.PortfolioImports.FirstOrDefaultAsync(i => i.Id == id, ct);

    public Task<PortfolioImport?> GetWithRowsAsync(Guid id, CancellationToken ct = default) =>
        db.PortfolioImports.AsNoTracking().Include(i => i.Rows).FirstOrDefaultAsync(i => i.Id == id, ct);

    public Task<bool> ExistsAsync(Guid insurerId, DateOnly referenceMonth, CancellationToken ct = default) =>
        db.PortfolioImports.AnyAsync(i => i.InsurerId == insurerId && i.ReferenceMonth == referenceMonth, ct);

    public Task<PortfolioImport?> GetPreviousWithRowsAsync(Guid insurerId, DateOnly referenceMonth, CancellationToken ct = default) =>
        db.PortfolioImports.AsNoTracking()
            .Include(i => i.Rows)
            .Where(i => i.InsurerId == insurerId && i.ReferenceMonth < referenceMonth && i.Status == PortfolioImportStatus.Processed)
            .OrderByDescending(i => i.ReferenceMonth)
            .FirstOrDefaultAsync(ct);

    public async Task<ImportChangeInfo?> GetChangeAsync(Guid changeId, CancellationToken ct = default)
    {
        var import = await db.PortfolioImports.AsNoTracking().Include(i => i.Changes)
            .FirstOrDefaultAsync(i => i.Changes.Any(c => c.Id == changeId), ct);
        return import is null ? null : new ImportChangeInfo(import.Id, import.InsurerId, import.ReferenceMonth, import.Changes.First(c => c.Id == changeId));
    }

    public void Add(PortfolioImport import) => db.PortfolioImports.Add(import);
    public void Remove(PortfolioImport import) => db.PortfolioImports.Remove(import);
}

internal sealed class PortfolioAnalysisRepository(VittaDbContext db) : Vitta.Application.Features.Portfolio.Analytics.IPortfolioAnalysisRepository
{
    public Task<PortfolioAnalysis?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.PortfolioAnalyses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<PortfolioAnalysis?> GetForUpdateAsync(Guid id, CancellationToken ct = default) =>
        db.PortfolioAnalyses.FirstOrDefaultAsync(a => a.Id == id, ct);

    // Ordenacao em memoria: o SQLite (dev) nao ordena DateTimeOffset no SQL. Poucas analises por corretora.
    public async Task<PortfolioAnalysis?> LatestAsync(CancellationToken ct = default) =>
        (await db.PortfolioAnalyses.AsNoTracking().ToListAsync(ct)).MaxBy(a => a.CreatedAt);

    public async Task<IReadOnlyList<PortfolioAnalysis>> ListAsync(int take, CancellationToken ct = default) =>
        (await db.PortfolioAnalyses.AsNoTracking().ToListAsync(ct)).OrderByDescending(a => a.CreatedAt).Take(take).ToList();

    public void Add(PortfolioAnalysis analysis) => db.PortfolioAnalyses.Add(analysis);
}

internal sealed class PortfolioOccurrenceRepository(VittaDbContext db) : IPortfolioOccurrenceRepository
{
    public Task<PortfolioOccurrence?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.PortfolioOccurrences.FirstOrDefaultAsync(o => o.Id == id, ct);
    public Task<bool> ExistsForChangeAsync(Guid portfolioChangeId, CancellationToken ct = default) =>
        db.PortfolioOccurrences.AnyAsync(o => o.PortfolioChangeId == portfolioChangeId, ct);
    public void Add(PortfolioOccurrence occurrence) => db.PortfolioOccurrences.Add(occurrence);
    public void Remove(PortfolioOccurrence occurrence) => db.PortfolioOccurrences.Remove(occurrence);
}

internal sealed class UserRepository(VittaDbContext db) : IUserRepository
{
    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) =>
        db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == email, ct);
    public Task<User?> FindForAuthAsync(Guid id, CancellationToken ct = default) => db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == id, ct);
    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
    public Task<bool> AnyAsync(CancellationToken ct = default) => db.Users.IgnoreQueryFilters().AnyAsync(ct);
    public Task<bool> AnySuperAdminAsync(CancellationToken ct = default) =>
        db.Users.IgnoreQueryFilters().AnyAsync(u => u.Role == UserRole.SuperAdmin, ct);
    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken ct = default) =>
        await db.Users.AsNoTracking().OrderBy(u => u.Name).ToListAsync(ct);
    public Task<int> CountActiveAdminsAsync(CancellationToken ct = default) =>
        db.Users.CountAsync(u => u.IsActive && u.Role == UserRole.Admin, ct);
    public async Task<IReadOnlyList<User>> ListSuperAdminsAsync(CancellationToken ct = default) =>
        await db.Users.IgnoreQueryFilters().Where(u => u.Role == UserRole.SuperAdmin).OrderBy(u => u.Name).ToListAsync(ct);
    public void Add(User user) => db.Users.Add(user);
}

internal sealed class CalendarFeedRepository(VittaDbContext db) : Application.Features.Social.ICalendarFeedRepository
{
    public Task<User?> FindUserAsync(string token, CancellationToken ct = default) =>
        db.Users.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.CalendarToken == token, ct);
}

internal sealed class ImportTemplateRepository(VittaDbContext db) : IImportTemplateRepository
{
    public Task<ImportTemplate?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.ImportTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<bool> NameExistsAsync(ImportTemplateKind kind, string name, Guid? exceptId, CancellationToken ct = default)
    {
        var target = TextNormalizer.ForSearch(name);
        var names = await db.ImportTemplates.AsNoTracking()
            .Where(t => t.Kind == kind && (exceptId == null || t.Id != exceptId))
            .Select(t => t.Name)
            .ToListAsync(ct);
        return names.Any(n => TextNormalizer.ForSearch(n) == target);
    }

    public void Add(ImportTemplate template) => db.ImportTemplates.Add(template);
    public void Remove(ImportTemplate template) => db.ImportTemplates.Remove(template);
}

internal sealed class AiSettingsRepository(VittaDbContext db) : IAiSettingsRepository
{
    public Task<AiSettings?> GetAsync(CancellationToken ct = default) => db.AiSettings.FirstOrDefaultAsync(ct);
    public void Add(AiSettings settings) => db.AiSettings.Add(settings);
    public void Remove(AiSettings settings) => db.AiSettings.Remove(settings);
}

internal sealed class NotificationSettingsRepository(VittaDbContext db) : INotificationSettingsRepository
{
    public Task<NotificationSettings?> GetAsync(CancellationToken ct = default) =>
        db.NotificationSettings.FirstOrDefaultAsync(ct);
    public void Add(NotificationSettings settings) => db.NotificationSettings.Add(settings);
}

internal sealed class ProspectImportRepository(VittaDbContext db) : IProspectImportRepository
{
    public Task<ProspectImport?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.ProspectImports.FirstOrDefaultAsync(x => x.Id == id, ct);
    public void Add(ProspectImport import) => db.ProspectImports.Add(import);
    public void Remove(ProspectImport import) => db.ProspectImports.Remove(import);
}

internal sealed class LeadCaptureSettingsRepository(VittaDbContext db) : ILeadCaptureSettingsRepository
{
    public Task<LeadCaptureSettings?> GetAsync(CancellationToken ct = default) =>
        db.LeadCaptureSettings.FirstOrDefaultAsync(ct);
    public void Add(LeadCaptureSettings settings) => db.LeadCaptureSettings.Add(settings);
}

internal sealed class BrokerSiteRepository(VittaDbContext db) : IBrokerSiteRepository
{
    public Task<BrokerSite?> GetAsync(CancellationToken ct = default) => db.BrokerSites.FirstOrDefaultAsync(ct);

    public async Task<Guid?> FindTenantIdByHostAsync(string host, CancellationToken ct = default) =>
        await (from s in db.BrokerSites.IgnoreQueryFilters()
               join t in db.Tenants on s.TenantId equals t.Id
               where s.Host == host && t.Status != Domain.Tenants.TenantStatus.Suspended
               select (Guid?)t.Id).FirstOrDefaultAsync(ct);

    public Task<bool> HostUsedByAnotherTenantAsync(string host, CancellationToken ct = default) =>
        db.BrokerSites.IgnoreQueryFilters().AnyAsync(s => s.Host == host && s.TenantId != db.CurrentTenantId, ct);
    public void Add(BrokerSite site) => db.BrokerSites.Add(site);
}

internal sealed class SiteImageRepository(VittaDbContext db) : ISiteImageRepository
{
    public Task<SiteImage?> GetAsync(string kind, CancellationToken ct = default) => db.SiteImages.FirstOrDefaultAsync(x => x.Kind == kind, ct);

    public async Task<IReadOnlyDictionary<string, DateTimeOffset>> VersionsAsync(CancellationToken ct = default) =>
        (await db.SiteImages.AsNoTracking().Select(x => new { x.Kind, x.CreatedAt, x.UpdatedAt }).ToListAsync(ct))
            .ToDictionary(x => x.Kind, x => x.UpdatedAt ?? x.CreatedAt);

    public void Add(SiteImage image) => db.SiteImages.Add(image);
    public void Remove(SiteImage image) => db.SiteImages.Remove(image);
}

internal sealed class ContactLogRepository(VittaDbContext db) : IContactLogRepository
{
    public Task<ContactLog?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.ContactLogs.FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<ContactLog>> ListByProspectAsync(Guid prospectId, CancellationToken ct = default) =>
        await db.ContactLogs.Where(x => x.ProspectId == prospectId).ToListAsync(ct);

    public void Add(ContactLog log) => db.ContactLogs.Add(log);
    public void Remove(ContactLog log) => db.ContactLogs.Remove(log);
}

internal sealed class TenantRepository(VittaDbContext db) : ITenantRepository
{
    public Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
    public Task<Tenant?> GetBySlugAsync(string slug, CancellationToken ct = default) => db.Tenants.FirstOrDefaultAsync(t => t.Slug == slug, ct);

    public async Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken ct = default)
    {
        var users = (await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.TenantId != null)
                .Select(u => new { TenantId = u.TenantId!.Value, u.LastLoginAt }).ToListAsync(ct))
            .GroupBy(u => u.TenantId)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Last: g.Max(u => u.LastLoginAt)));
        return (await db.Tenants.AsNoTracking().ToListAsync(ct))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new TenantSummary(t.Id, t.Name, t.Slug, t.Status, t.CreatedAt,
                users.TryGetValue(t.Id, out var u) ? u.Count : 0, users.TryGetValue(t.Id, out var v) ? v.Last : null))
            .ToList();
    }

    public Task<bool> AnyAsync(CancellationToken ct = default) => db.Tenants.AnyAsync(ct);

    public void Add(Tenant tenant) => db.Tenants.Add(tenant);
}

internal sealed class SocialSettingsRepository(VittaDbContext db) : ISocialSettingsRepository
{
    public Task<SocialSettings?> GetAsync(CancellationToken ct = default) => db.SocialSettings.FirstOrDefaultAsync(ct);
    public void Add(SocialSettings settings) => db.SocialSettings.Add(settings);
}

internal sealed class SocialAccountRepository(VittaDbContext db) : ISocialAccountRepository
{
    public async Task<IReadOnlyList<SocialAccount>> ListAsync(CancellationToken ct = default) =>
        await db.SocialAccounts.OrderBy(a => a.Channel).ToListAsync(ct);
    public Task<SocialAccount?> GetAsync(SocialChannel channel, CancellationToken ct = default) =>
        db.SocialAccounts.FirstOrDefaultAsync(a => a.Channel == channel, ct);
    public void Add(SocialAccount account) => db.SocialAccounts.Add(account);
    public void Remove(SocialAccount account) => db.SocialAccounts.Remove(account);
    public Task<SocialConnectRequest?> GetRequestAsync(Guid id, CancellationToken ct = default) =>
        db.SocialConnectRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
    public void AddRequest(SocialConnectRequest request) => db.SocialConnectRequests.Add(request);
    public void RemoveRequest(SocialConnectRequest request) => db.SocialConnectRequests.Remove(request);
}

internal sealed class SocialPostRepository(VittaDbContext db) : ISocialPostRepository
{
    private static readonly SocialPostStatus[] Due = [SocialPostStatus.Approved, SocialPostStatus.Publishing];

    public Task<SocialPost?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.SocialPosts.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<SocialPost>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
        await db.SocialPosts.AsNoTracking().Where(p => p.ScheduledFor >= from && p.ScheduledFor < to).OrderBy(p => p.ScheduledFor).ToListAsync(ct);

    public async Task<IReadOnlyList<SocialPost>> ListDueAsync(DateTimeOffset now, CancellationToken ct = default) =>
        await db.SocialPosts.Where(p => Due.Contains(p.Status) && p.ScheduledFor <= now).OrderBy(p => p.ScheduledFor).ToListAsync(ct);

    public async Task<IReadOnlyList<SocialPost>> ListOverdueAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var limit = now.AddMinutes(-10);
        return await db.SocialPosts
            .Where(p => (p.Status == SocialPostStatus.Draft && p.ScheduledFor < limit) || p.Status == SocialPostStatus.Publishing)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DateTimeOffset>> ScheduledDatesAsync(DateTimeOffset from, CancellationToken ct = default) =>
        await db.SocialPosts.AsNoTracking()
            .Where(p => p.ScheduledFor >= from && p.Status != SocialPostStatus.Discarded && p.Status != SocialPostStatus.Expired)
            .Select(p => p.ScheduledFor).ToListAsync(ct);

    public async Task<IReadOnlyList<string>> RecentTopicsAsync(int take, CancellationToken ct = default) =>
        await db.SocialPosts.AsNoTracking().Where(p => p.Status != SocialPostStatus.Discarded)
            .OrderByDescending(p => p.ScheduledFor).Select(p => p.TopicLabel).Take(take).ToListAsync(ct);

    public void Add(SocialPost post) => db.SocialPosts.Add(post);

    public Task<SocialPostImage?> GetImageAsync(Guid postId, PostArtVariant variant, CancellationToken ct = default) =>
        db.SocialPostImages.FirstOrDefaultAsync(i => i.PostId == postId && i.Variant == variant, ct);

    public Task<SocialPostImage?> GetPublicImageAsync(Guid postId, PostArtVariant variant, CancellationToken ct = default) =>
        (from i in db.SocialPostImages.IgnoreQueryFilters().AsNoTracking()
         join p in db.SocialPosts.IgnoreQueryFilters() on i.PostId equals p.Id
         where i.PostId == postId && i.Variant == variant && i.TenantId == p.TenantId
               && (p.Status == SocialPostStatus.Approved || p.Status == SocialPostStatus.Publishing
                   || p.Status == SocialPostStatus.Published || p.Status == SocialPostStatus.PartiallyPublished)
         select i).FirstOrDefaultAsync(ct);

    public Task<SocialPost?> GetPublicAsync(Guid postId, CancellationToken ct = default) =>
        db.SocialPosts.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == postId && p.Status != SocialPostStatus.Draft
            && p.Status != SocialPostStatus.Discarded && p.Status != SocialPostStatus.Expired, ct);

    public void AddImage(SocialPostImage image) => db.SocialPostImages.Add(image);

    public Task<SocialPostPhoto?> GetPhotoAsync(Guid postId, CancellationToken ct = default) =>
        db.SocialPostPhotos.FirstOrDefaultAsync(p => p.PostId == postId, ct);
    public void AddPhoto(SocialPostPhoto photo) => db.SocialPostPhotos.Add(photo);
    public void RemovePhoto(SocialPostPhoto photo) => db.SocialPostPhotos.Remove(photo);
}

internal sealed class SocialDeliveryRepository(VittaDbContext db) : Application.Features.Social.ISocialDeliveryRepository
{
    public async Task<IReadOnlyList<Application.Features.Social.QueueClient>> ClientsAsync(CancellationToken ct = default) =>
        await db.Clients.AsNoTracking()
            .Select(c => new Application.Features.Social.QueueClient(c.Id, c.FullName, c.Phone, c.AcceptsMessages,
                db.Policies.Any(p => p.ClientId == c.Id && p.Status == PolicyStatus.Active),
                false, null, false, false))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Application.Features.Social.QueueClient>> ProspectsAsync(CancellationToken ct = default) =>
        await db.Prospects.AsNoTracking()
            .Where(p => p.ConvertedClientId == null && p.Stage != ProspectStage.Won && p.Stage != ProspectStage.Lost)
            .Select(p => new Application.Features.Social.QueueClient(p.Id, p.Name, p.Phone, p.AcceptsMessages, false,
                true, p.Phone2, p.ConsentAt != null, p.Cnpj != null))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SocialPostDelivery>> ListByProspectAsync(Guid prospectId, CancellationToken ct = default) =>
        await db.SocialPostDeliveries.Where(d => d.ProspectId == prospectId).ToListAsync(ct);

    public async Task<IReadOnlyList<SocialPostDelivery>> ListAsync(Guid postId, CancellationToken ct = default) =>
        await db.SocialPostDeliveries.AsNoTracking().Where(d => d.PostId == postId).ToListAsync(ct);

    public Task<SocialPostDelivery?> GetAsync(Guid postId, Guid contactId, CancellationToken ct = default) =>
        db.SocialPostDeliveries.FirstOrDefaultAsync(d => d.PostId == postId && (d.ClientId == contactId || d.ProspectId == contactId), ct);

    public Task<int> CountSentAsync(Guid? userId, DateTimeOffset since, CancellationToken ct = default) =>
        db.SocialPostDeliveries.CountAsync(d => d.UserId == userId && d.Status == DeliveryStatus.Sent && d.At >= since, ct);

    public void Add(SocialPostDelivery delivery) => db.SocialPostDeliveries.Add(delivery);
    public void Remove(SocialPostDelivery delivery) => db.SocialPostDeliveries.Remove(delivery);

    public async Task ClearAsync(Guid postId, CancellationToken ct = default) =>
        db.SocialPostDeliveries.RemoveRange(await db.SocialPostDeliveries.Where(d => d.PostId == postId).ToListAsync(ct));
}

/// <summary>Clientes com ocorrencia de falecimento (pelo cadastro ou pelo CPF): nunca recebem parabens.</summary>
internal sealed record DeceasedClients(HashSet<Guid> Ids, HashSet<string> Cpfs)
{
    public static async Task<DeceasedClients> LoadAsync(VittaDbContext db, CancellationToken ct)
    {
        var rows = await db.PortfolioOccurrences.AsNoTracking().Where(o => o.Category == Domain.Portfolio.OccurrenceCategory.Death)
            .Select(o => new { o.ClientId, o.HolderCpf }).ToListAsync(ct);
        return new DeceasedClients(rows.Where(r => r.ClientId != null).Select(r => r.ClientId!.Value).ToHashSet(),
            rows.Where(r => r.HolderCpf != null).Select(r => r.HolderCpf!).ToHashSet());
    }

    public bool Contains(Guid id, Domain.Common.Cpf cpf) => Ids.Contains(id) || Cpfs.Contains(cpf.Value);
}

internal sealed class ClientMailRepository(VittaDbContext db) : Application.Features.Notifications.IClientMailRepository
{
    public Task<Domain.Settings.ClientMailSettings?> GetSettingsAsync(CancellationToken ct = default) => db.ClientMailSettings.FirstOrDefaultAsync(ct);
    public void Add(Domain.Settings.ClientMailSettings settings) => db.ClientMailSettings.Add(settings);

    public async Task<IReadOnlyList<Application.Features.Notifications.MailClient>> ReachableAsync(CancellationToken ct = default)
    {
        var rows = await db.Clients.AsNoTracking().Where(c => c.AcceptsMessages && c.Email != null)
            .Select(c => new { c.Id, c.FullName, c.Email, c.BirthDate, c.Cpf }).ToListAsync(ct);
        var dead = await DeceasedClients.LoadAsync(db, ct);
        return rows.Where(c => !dead.Contains(c.Id, c.Cpf))
            .Select(c => new Application.Features.Notifications.MailClient(c.Id, c.FullName, c.Email!, c.BirthDate)).ToList();
    }

    public async Task<IReadOnlySet<Guid>> HandledAsync(Domain.Clients.MessageOccasion occasion, int year, CancellationToken ct = default) =>
        (await db.ClientMessages.AsNoTracking().Where(m => m.Occasion == occasion && m.Year == year).Select(m => m.ClientId).ToListAsync(ct)).ToHashSet();

    public Task<int> CountAllTenantsSinceAsync(DateTimeOffset since, CancellationToken ct = default) =>
        db.ClientMessages.IgnoreQueryFilters().CountAsync(m => m.Channel == Domain.Clients.MessageChannel.Email && m.SentAt >= since, ct);

    public Task<int> CountSentSinceAsync(DateTimeOffset since, CancellationToken ct = default) =>
        db.ClientMessages.CountAsync(m => m.Channel == Domain.Clients.MessageChannel.Email && m.Status == Domain.Clients.MessageStatus.Sent && m.SentAt >= since, ct);

    public Task<int> CountClientsAsync(CancellationToken ct = default) => db.Clients.CountAsync(ct);

    public async Task<IReadOnlyList<Application.Features.Notifications.MailFailureDto>> FailuresSinceAsync(DateTimeOffset since, CancellationToken ct = default) =>
        (await (from m in db.ClientMessages.AsNoTracking()
                join c in db.Clients on m.ClientId equals c.Id
                where m.Status == Domain.Clients.MessageStatus.Failed && m.SentAt >= since
                select new Application.Features.Notifications.MailFailureDto(c.Id, c.FullName, c.Email, m.SentAt)).ToListAsync(ct))
        .OrderByDescending(f => f.At).Take(20).ToList();

    public Task<Domain.Clients.ClientMessage?> FindInAnyTenantAsync(Guid id, CancellationToken ct = default) =>
        db.ClientMessages.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(m => m.Id == id && m.Channel == Domain.Clients.MessageChannel.Email, ct);

    public void Add(Domain.Clients.ClientMessage message) => db.ClientMessages.Add(message);
    public void Remove(Domain.Clients.ClientMessage message) => db.ClientMessages.Remove(message);
}

internal sealed class ClientMessageRepository(VittaDbContext db) : Application.Features.Social.IClientMessageRepository
{
    public async Task<IReadOnlyList<Application.Features.Social.BirthdayClient>> BirthdayClientsAsync(CancellationToken ct = default)
    {
        var rows = await db.Clients.AsNoTracking().Where(c => c.BirthDate != null)
            .Select(c => new { c.Id, c.FullName, c.Phone, BirthDate = c.BirthDate!.Value, c.AcceptsMessages, c.Cpf }).ToListAsync(ct);
        var dead = await DeceasedClients.LoadAsync(db, ct);
        return rows.Where(c => !dead.Contains(c.Id, c.Cpf))
            .Select(c => new Application.Features.Social.BirthdayClient(c.Id, c.FullName, c.Phone, c.BirthDate, c.AcceptsMessages)).ToList();
    }

    public async Task<IReadOnlyList<Application.Features.Social.SentMessage>> SentAsync(
        Domain.Clients.MessageOccasion occasion, IReadOnlyCollection<int> years, CancellationToken ct = default) =>
        await db.ClientMessages.AsNoTracking().Where(m => m.Occasion == occasion && years.Contains(m.Year) && m.Status == Domain.Clients.MessageStatus.Sent)
            .Select(m => new Application.Features.Social.SentMessage(m.ClientId, m.Year, m.SentAt, m.Channel)).ToListAsync(ct);

    public Task<bool> ExistsAsync(Guid clientId, Domain.Clients.MessageOccasion occasion, int year, Domain.Clients.MessageChannel channel,
        CancellationToken ct = default) =>
        db.ClientMessages.AnyAsync(m => m.ClientId == clientId && m.Occasion == occasion && m.Year == year && m.Channel == channel, ct);

    public void Add(Domain.Clients.ClientMessage message) => db.ClientMessages.Add(message);

    public async Task<bool> RemoveAsync(Guid clientId, Domain.Clients.MessageOccasion occasion, int year, Domain.Clients.MessageChannel channel,
        CancellationToken ct = default)
    {
        var found = await db.ClientMessages.Where(m => m.ClientId == clientId && m.Occasion == occasion && m.Year == year && m.Channel == channel)
            .ToListAsync(ct);
        db.ClientMessages.RemoveRange(found);
        return found.Count > 0;
    }
}

internal sealed class PasskeyRepository(VittaDbContext db) : Application.Features.Auth.IPasskeyRepository
{
    public Task<UserPasskey?> GetByCredentialAsync(string credentialId, CancellationToken ct = default) =>
        db.UserPasskeys.FirstOrDefaultAsync(p => p.CredentialId == credentialId, ct);
    public async Task<IReadOnlyList<UserPasskey>> ListAsync(Guid userId, CancellationToken ct = default) =>
        await db.UserPasskeys.Where(p => p.UserId == userId).ToListAsync(ct);
    public void Add(UserPasskey passkey) => db.UserPasskeys.Add(passkey);
    public void Remove(UserPasskey passkey) => db.UserPasskeys.Remove(passkey);
}
