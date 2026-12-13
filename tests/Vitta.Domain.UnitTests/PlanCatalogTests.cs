using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.Domain.UnitTests;

public class PlanCatalogTests
{
    private static readonly PlanCatalog C = PlanCatalog.Default;

    [Theory]
    [InlineData(0, 1, PlanTier.Small)]
    [InlineData(300, 2, PlanTier.Small)]
    [InlineData(301, 2, PlanTier.Medium)]
    [InlineData(200, 3, PlanTier.Small)] // 1 extra sai mais barato que a Media
    [InlineData(200, 6, PlanTier.Medium)]
    [InlineData(800, 6, PlanTier.Medium)]
    [InlineData(1500, 5, PlanTier.Medium)]
    [InlineData(1501, 1, PlanTier.Large)]
    [InlineData(100, 40, PlanTier.Large)]
    public void Classify_ByPoliciesAndUsers(int policies, int users, PlanTier expected) => Assert.Equal(expected, C.Classify(policies, users));

    [Fact]
    public void Quote_ExtraUsers_Annual_AndFounder()
    {
        var small = C.Quote(PlanTier.Small, users: 4);
        Assert.Equal(117m, small.Base);
        Assert.Equal(2, small.ExtraUsers);
        Assert.Equal(58m, small.ExtraUsersTotal);
        Assert.Equal(175m, small.Monthly);
        Assert.Equal(1750m, small.AnnualTotal); // paga 10 meses
        Assert.Equal(0m, small.SetupFee);

        var large = C.Quote(PlanTier.Large, users: 16);
        Assert.Equal(397m + 19m, large.Monthly);
        Assert.Equal(800m, large.SetupFee);

        var founder = C.Quote(PlanTier.Medium, users: 5, founderPrice: 117m);
        Assert.True(founder.Founder);
        Assert.Equal(117m, founder.Monthly);
        Assert.Equal(300m, founder.SetupFee);
    }

    [Fact]
    public void Default_ModulesGrowWithThePlan()
    {
        Assert.DoesNotContain(TenantModule.Growth, C.Get(PlanTier.Small).Modules);
        Assert.Contains(TenantModule.Growth, C.Get(PlanTier.Medium).Modules);
        Assert.DoesNotContain(TenantModule.SocialAi, C.Get(PlanTier.Medium).Modules);
        Assert.Contains(TenantModule.SocialAi, C.Get(PlanTier.Large).Modules);
        Assert.Equal(AnalysisFrequency.Monthly, C.Get(PlanTier.Small).AnalysisFrequency);
        Assert.True(C.Validate().IsSuccess);
    }

    [Fact]
    public void Validate_RejectsShrinkingLimitsAndNegativePrices()
    {
        var plans = C.Plans.ToList();
        plans[1] = plans[1] with { MaxPolicies = 200 };
        Assert.Equal("Plans.InvalidLimits", (C with { Plans = plans }).Validate().Error.Code);

        plans = C.Plans.ToList();
        plans[0] = plans[0] with { MonthlyPrice = -1 };
        Assert.Equal("Plans.InvalidValues", (C with { Plans = plans }).Validate().Error.Code);
        Assert.True((C with { TrialDays = 200 }).Validate().IsFailure);
    }

    [Fact]
    public void Tenant_Trial_And_Founder()
    {
        var now = DateTimeOffset.UtcNow;
        var t = Tenant.Create("Teste", "teste").Value;
        t.SetStatus(TenantStatus.Trial);
        t.SetPlan(PlanTier.Small, BillingCycle.Monthly, C.Get(PlanTier.Small).Modules);
        t.SetTrialEnd(now.AddDays(3));
        Assert.True(t.InTrial(now));
        Assert.False(t.InTrial(now.AddDays(4)));
        Assert.True(t.TrialExpired(now.AddDays(4)));
        Assert.False(t.HasModule(TenantModule.SocialAi));

        var today = DateOnly.FromDateTime(now.Date);
        t.SetFounder(117m, today.AddMonths(12));
        Assert.Equal(117m, t.FounderPriceOn(today));
        Assert.Null(t.FounderPriceOn(today.AddMonths(13)));
    }
}
