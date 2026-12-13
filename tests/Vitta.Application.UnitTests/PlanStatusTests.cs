using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Features.Platform;
using Vitta.Application.Features.Portfolio.Analytics;
using Vitta.Domain.Platform;
using Vitta.Domain.Portfolio;
using Vitta.Domain.Tenants;

namespace Vitta.Application.UnitTests;

public class PlanStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);
    private static readonly PlanCatalog C = PlanCatalog.Default;

    private static Tenant Small()
    {
        var t = Tenant.Create("Pequena", "pequena").Value;
        t.SetPlan(PlanTier.Small, BillingCycle.Monthly, C.Get(PlanTier.Small).Modules);
        return t;
    }

    [Fact]
    public void OverLimit_TwoMonthsInARow_WarnsAndSuggests()
    {
        var t = Small();
        var nov = PlanUsage.Create(t.Id, new DateOnly(2026, 11, 1));
        nov.Raise(350, 2);
        var status = PlanStatus.Build(t, C, new PlanCounts(320, 2), [nov], Now);

        Assert.Equal(2, status.OverLimitMonths);
        Assert.True(status.Warning);
        Assert.Equal(PlanTier.Medium, status.SuggestedTier);
        Assert.Equal(AnalysisFrequency.Monthly, status.AnalysisFrequency);
    }

    [Fact]
    public void OverLimit_OnlyThisMonth_NoWarning_AndGapBreaksTheStreak()
    {
        var t = Small();
        var oct = PlanUsage.Create(t.Id, new DateOnly(2026, 10, 1));
        oct.Raise(400, 2); // outubro acima, novembro sem registro
        var status = PlanStatus.Build(t, C, new PlanCounts(320, 2), [oct], Now);
        Assert.Equal(1, status.OverLimitMonths);
        Assert.False(status.Warning);
    }

    [Fact]
    public void Price_IncludesExtraUsers_AndTrialCountsDown()
    {
        var t = Small();
        t.SetStatus(TenantStatus.Trial);
        t.SetTrialEnd(Now.AddDays(5).AddHours(-1));
        var status = PlanStatus.Build(t, C, new PlanCounts(10, 3), [], Now);
        Assert.Equal(5, status.TrialDaysLeft);
        Assert.True(status.InTrial);
        Assert.Equal(AnalysisFrequency.Weekly, status.AnalysisFrequency); // teste: tudo liberado
        Assert.Equal(117m + 29m, status.Price!.Monthly);
    }

    [Fact]
    public void Schedule_Monthly_OnlyOnTheFirst_NoChangeTriggers()
    {
        var local = new DateTime(2026, 12, 9, 12, 0, 0);
        var lastAt = new DateTimeOffset(2026, 12, 1, 11, 5, 0, TimeSpan.Zero); // dia 1, ja enviada
        var changed = Now.AddHours(-2);
        Assert.Null(PortfolioAnalysisSchedule.Decide(Now, local, changed, lastAt, lastAt, AnalysisFrequency.Monthly));
        Assert.NotNull(PortfolioAnalysisSchedule.Decide(Now, local, changed, lastAt, lastAt, AnalysisFrequency.Weekly)); // semanal sairia

        var november = new DateTimeOffset(2026, 11, 2, 11, 5, 0, TimeSpan.Zero);
        Assert.Equal(AnalysisTrigger.Monthly, PortfolioAnalysisSchedule.Decide(Now, local, changed, november, november, AnalysisFrequency.Monthly));
    }
}
