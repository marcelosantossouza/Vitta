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

public sealed class BillingTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    [Theory]
    [InlineData("529.982.247-25", "52998224725")]
    [InlineData("11.222.333/0001-81", "11222333000181")]
    [InlineData("111.111.111-11", null)]
    [InlineData("529.982.247-26", null)]
    [InlineData("123", null)]
    public void TaxDocument_ValidatesCpfAndCnpj(string input, string? expected) => Assert.Equal(expected, TaxDocument.Normalize(input));

    [Fact]
    public void Subscription_State_OverdueWarningThenReadOnly_CanceledBlocks()
    {
        var s = Subscription.Create(Guid.NewGuid(), "simulado", "cus", "52998224725", DateTimeOffset.UtcNow);
        s.Start("sub", PaymentMethod.Pix, BillingCycle.Annual, 1970, Today, DateTimeOffset.UtcNow);
        Assert.Equal(BillingState.Ok, s.State(Today, 10));
        Assert.Equal(164.17m, s.MonthlyEquivalent);

        s.Reconcile(Today.AddDays(-9));
        Assert.Equal(BillingState.Warning, s.State(Today, 10));
        Assert.Equal(BillingState.ReadOnly, s.State(Today.AddDays(1), 10));
        Assert.True(Subscription.Blocks(s.State(Today.AddDays(1), 10)));

        s.Reconcile(null);
        Assert.Equal(BillingState.Ok, s.State(Today.AddDays(1), 10));

        s.Cancel("saiu", DateTimeOffset.UtcNow);
        s.Reconcile(Today); // cancelada nao volta sozinha
        Assert.Equal(BillingState.Canceled, s.State(Today, 10));
    }

    [Fact]
    public void Settings_Validate()
    {
        Assert.True(BillingSettings.Default.Validate().IsSuccess);
        Assert.True((BillingSettings.Default with { ReadOnlyAfterDays = 0 }).Validate().IsFailure);
        Assert.True((BillingSettings.Default with { IssRate = 11 }).Validate().IsFailure);
        Assert.True((BillingSettings.Default with { ServiceInvoiceEnabled = true, ServiceDescription = " " }).Normalized().Validate().IsFailure);
    }
}
