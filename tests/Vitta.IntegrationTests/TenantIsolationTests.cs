using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Insurers;
using Vitta.Domain.Prospects;
using Vitta.Domain.Referrals;
using Vitta.Domain.Settings;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;
using Vitta.Persistence.Context;

namespace Vitta.IntegrationTests;

/// <summary>Isolamento entre corretoras no proprio banco (filtro global + SaveChanges), com as migrations reais.</summary>
public sealed class TenantIsolationTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly Guid _a;
    private readonly Guid _b;

    public TenantIsolationTests()
    {
        using var setup = _db.Context(null);
        setup.Database.Migrate();
        var a = Tenant.Create("Corretora A", "corretora-a").Value;
        var b = Tenant.Create("Corretora B", "corretora-b").Value;
        setup.Tenants.AddRange(a, b);
        setup.SaveChanges();
        (_a, _b) = (a.Id, b.Id);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Tipos que podem ficar sem TenantId (lista fechada). Entidade nova sem TenantId quebra este teste.</summary>
    private static readonly Type[] Global =
    [
        typeof(Tenant), typeof(Insurer), typeof(User),
        // Do usuario (que pode ser da equipe da Vitta, sem corretora) e lido antes de entrar: sempre buscado pelo dono.
        typeof(Domain.Users.UserPasskey),
        // Area da Vitta: dados da plataforma (sem corretora), so o superadmin acessa.
        typeof(Domain.Platform.PlatformSettings), typeof(Domain.Platform.AuditEntry), typeof(Domain.Platform.Announcement),
        typeof(Domain.Platform.UsageCounter), typeof(Domain.Platform.LibraryTemplate), typeof(Domain.Platform.PlanUsage), typeof(Domain.Platform.Proposal),
        typeof(Domain.Platform.Subscription), typeof(Domain.Platform.Invoice), typeof(Domain.Platform.LegalAcceptance),
    ];

    [Fact]
    public void EveryEntity_BelongsToATenant_ExceptTheClosedList()
    {
        using var ctx = _db.Context(_a);
        var missing = ctx.Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && !Global.Contains(t.ClrType) && !typeof(ITenantOwned).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType.Name)
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public async Task DataOfOneTenant_IsInvisibleToAnother_InEveryTable()
    {
        Guid clientId;
        await using (var a = _db.Context(_a))
        {
            var client = Client.Create("Ana", "529.982.247-25", null, null, null).Value;
            clientId = client.Id;
            a.Clients.Add(client);
            a.Prospects.Add(Prospect.Create("Bruno", "21999990000", null, "site").Value);
            a.ReferralGroups.Add(ReferralGroup.Create("Grupo", "GRP", null, null, null).Value);
            a.LeadCaptureSettings.Add(LeadCaptureSettings.CreateDefault());
            a.NotificationSettings.Add(NotificationSettings.CreateDefault());
            a.BrokerSites.Add(BrokerSite.CreateDefault());
            a.SiteImages.Add(SiteImage.Create("logo", Png()).Value);
            await a.SaveChangesAsync();
        }

        await using var b = _db.Context(_b);
        foreach (var type in TenantOwnedTypes(b))
        {
            Assert.Equal(0, await CountAsync(b, type, ignoreFilters: false));
        }

        Assert.Null(await b.Clients.FirstOrDefaultAsync(c => c.Id == clientId));
        Assert.Null(await b.Clients.FindAsync(clientId));
        Assert.True(await CountAsync(b, typeof(Client), ignoreFilters: true) == 1);

        await using var again = _db.Context(_a);
        Assert.Equal(1, await again.Clients.CountAsync());
        Assert.Equal(_a, (await again.Prospects.SingleAsync()).TenantId);
    }

    [Fact]
    public async Task WithoutTenant_QueriesReturnNothing_AndSavingFails()
    {
        await using (var a = _db.Context(_a))
        {
            a.Clients.Add(Client.Create("Ana", "529.982.247-25", null, null, null).Value);
            await a.SaveChangesAsync();
        }

        await using var none = _db.Context(null);
        Assert.Equal(0, await none.Clients.CountAsync());
        none.Prospects.Add(Prospect.Create("X", "21999990000", null, null).Value);
        await Assert.ThrowsAsync<TenantIsolationException>(() => none.SaveChangesAsync());
    }

    [Fact]
    public async Task ChangingOrDeletingAnotherTenantsRow_Throws()
    {
        await using (var a = _db.Context(_a))
        {
            a.Clients.Add(Client.Create("Ana", "529.982.247-25", null, null, null).Value);
            await a.SaveChangesAsync();
        }

        await using var b = _db.Context(_b);
        var stolen = await b.Clients.IgnoreQueryFilters().SingleAsync();
        stolen.Update("Outro nome", null, null, null, null);
        await Assert.ThrowsAsync<TenantIsolationException>(() => b.SaveChangesAsync());

        b.ChangeTracker.Clear();
        b.Clients.Remove(await b.Clients.IgnoreQueryFilters().SingleAsync());
        await Assert.ThrowsAsync<TenantIsolationException>(() => b.SaveChangesAsync());
    }

    [Fact]
    public async Task SameCpfAndSameReferralCode_AllowedInDifferentTenants()
    {
        foreach (var tenant in new[] { _a, _b })
        {
            await using var ctx = _db.Context(tenant);
            ctx.Clients.Add(Client.Create("Ana", "529.982.247-25", null, null, null).Value);
            ctx.ReferralGroups.Add(ReferralGroup.Create("Grupo", "GRP", null, null, null).Value);
            await ctx.SaveChangesAsync();
        }

        await using var all = _db.Context(null);
        Assert.Equal(2, await all.Clients.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task OneSettingsRowPerTenant()
    {
        foreach (var tenant in new[] { _a, _b })
        {
            await using var ctx = _db.Context(tenant);
            ctx.LeadCaptureSettings.Add(LeadCaptureSettings.CreateDefault());
            await ctx.SaveChangesAsync();
        }

        await using var a = _db.Context(_a);
        a.LeadCaptureSettings.Add(LeadCaptureSettings.CreateDefault());
        await Assert.ThrowsAsync<DbUpdateException>(() => a.SaveChangesAsync());
    }

    [Fact]
    public async Task Users_NewUserGetsCurrentTenant_AndListsAreFiltered()
    {
        await using (var a = _db.Context(_a))
        {
            a.Users.Add(WithPassword(User.Create("Ana", "ana@a.com", UserRole.Admin).Value));
            await a.SaveChangesAsync();
        }

        await using (var none = _db.Context(null))
        {
            none.Users.Add(WithPassword(User.CreateSuperAdmin("Equipe", "equipe@vitta.com").Value));
            await none.SaveChangesAsync();
            Assert.Equal(_a, (await none.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "ana@a.com")).TenantId);
            Assert.Null((await none.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "equipe@vitta.com")).TenantId);
        }

        await using var b = _db.Context(_b);
        Assert.Empty(await b.Users.ToListAsync());
    }

    private static IEnumerable<Type> TenantOwnedTypes(DbContext ctx) =>
        ctx.Model.GetEntityTypes().Where(t => !t.IsOwned() && typeof(ITenantOwned).IsAssignableFrom(t.ClrType)).Select(t => t.ClrType);

    private static Task<int> CountAsync(DbContext ctx, Type type, bool ignoreFilters) =>
        (Task<int>)typeof(TenantIsolationTests).GetMethod(nameof(CountGeneric), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type).Invoke(null, [ctx, ignoreFilters])!;

    private static Task<int> CountGeneric<T>(DbContext ctx, bool ignoreFilters) where T : class =>
        (ignoreFilters ? ctx.Set<T>().IgnoreQueryFilters() : ctx.Set<T>()).CountAsync();

    private static User WithPassword(User u)
    {
        u.SetPasswordHash("hash");
        return u;
    }

    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
}
