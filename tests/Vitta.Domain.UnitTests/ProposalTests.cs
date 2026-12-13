using Vitta.Domain.Platform;

namespace Vitta.Domain.UnitTests;

public sealed class ProposalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.Date);

    private static ProposalLead Lead(string email = "paula@lumen.test") =>
        new("  Lumen Seguros ", "Paula", email, null, 820, 6, null, true, false);

    private static ProposalTerms Terms(decimal price = 117, int extras = 1) =>
        new(PlanTier.Medium, BillingCycle.Monthly, price, extras, 29, 300, true, 12, 10, 14, "  ");

    private static Proposal New() => Proposal.Create("2026-0001", Lead(), Terms(), Today.AddDays(15), "equipe@vitta.test").Value;

    [Fact]
    public void Create_StartsAsDraft_WithRandomToken_AndTotals()
    {
        var a = New();
        var b = New();
        Assert.Equal(ProposalStatus.Draft, a.Status);
        Assert.Equal(32, a.Token.Length);
        Assert.NotEqual(a.Token, b.Token);
        Assert.Equal("Lumen Seguros", a.Lead.BrokerName);
        Assert.Null(a.Terms.Notes);
        Assert.Equal(146m, a.Terms.MonthlyTotal);
        Assert.Equal(1460m, a.Terms.AnnualTotal);
    }

    [Fact]
    public void Create_RejectsInvalidEmailAndNegativePrice()
    {
        Assert.True(Proposal.Create("1", Lead("sem-arroba"), Terms(), Today, "x").IsFailure);
        Assert.True(Proposal.Create("1", Lead(), Terms(price: -1), Today, "x").IsFailure);
    }

    [Fact]
    public void Lifecycle_SentViewedAccepted_ThenClosed()
    {
        var p = New();
        p.MarkSent(Now);
        Assert.Equal(ProposalStatus.Sent, p.Status);
        p.MarkViewed(Now.AddHours(1));
        Assert.Equal(ProposalStatus.Viewed, p.Status);
        p.MarkSent(Now.AddHours(2)); // reenviar nao volta para "Enviada"
        Assert.Equal(ProposalStatus.Viewed, p.Status);

        var tenant = Guid.NewGuid();
        Assert.True(p.Accept(tenant, Now.AddDays(1)).IsSuccess);
        Assert.Equal(tenant, p.TenantId);
        Assert.True(p.Decline("tarde demais", Now.AddDays(2)).IsFailure);
        Assert.False(p.IsExpired(Today.AddDays(100)));
    }

    [Fact]
    public void Expires_AfterValidUntil_OnlyWhileOpen()
    {
        var p = New();
        Assert.True(p.IsOpen(Today.AddDays(15)));
        Assert.True(p.IsExpired(Today.AddDays(16)));
        Assert.False(p.IsOpen(Today.AddDays(16)));
        Assert.True(p.Decline(null, Now).IsSuccess);
        Assert.False(p.IsExpired(Today.AddDays(16)));
    }
}
