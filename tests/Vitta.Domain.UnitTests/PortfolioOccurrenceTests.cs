using Vitta.Domain.Portfolio;

namespace Vitta.Domain.UnitTests;

public class PortfolioOccurrenceTests
{
    private static readonly Guid Insurer = Guid.NewGuid();
    private static readonly DateOnly Nov = new(2026, 11, 1);

    private static OccurrenceTarget Target(string? policy = "123", string cpf = "52998224725", Guid? changeId = null) =>
        new(null, "Ana", cpf, Insurer, policy, null, changeId);

    private static OccurrenceDetails Details(
        OccurrenceCategory category, OccurrenceImpact? impact = null, DateOnly? month = null, DateOnly? back = null, decimal? revenue = null,
        string? replacement = null) =>
        new(category, impact, "  obs  ", month ?? Nov, back, revenue, null, replacement);

    [Theory]
    [InlineData(OccurrenceCategory.PlanMigration, OccurrenceImpact.Deferral)]
    [InlineData(OccurrenceCategory.PolicyChange, OccurrenceImpact.Deferral)]
    [InlineData(OccurrenceCategory.CancelledByClient, OccurrenceImpact.Loss)]
    [InlineData(OccurrenceCategory.NonPayment, OccurrenceImpact.Loss)]
    [InlineData(OccurrenceCategory.BrokerChange, OccurrenceImpact.Loss)]
    [InlineData(OccurrenceCategory.Death, OccurrenceImpact.Loss)]
    public void EachCategory_SaysIfLossOrDeferral_EvenIfAnotherImpactIsSent(OccurrenceCategory category, OccurrenceImpact expected)
    {
        var other = expected == OccurrenceImpact.Loss ? OccurrenceImpact.Deferral : OccurrenceImpact.Loss;

        var o = PortfolioOccurrence.Create(Target(), Details(category, other), Guid.NewGuid(), "Marina").Value;

        Assert.Equal(expected, o.Impact);
        Assert.Equal(("obs", "Marina"), (o.Description, o.MarkedByName));
    }

    [Fact]
    public void Other_LetsTheBrokerChoose_DefaultLoss()
    {
        Assert.Equal(OccurrenceImpact.Loss, PortfolioOccurrence.Create(Target(), Details(OccurrenceCategory.Other), null, null).Value.Impact);
        Assert.Equal(OccurrenceImpact.Deferral,
            PortfolioOccurrence.Create(Target(), Details(OccurrenceCategory.Other, OccurrenceImpact.Deferral), null, null).Value.Impact);
    }

    [Fact]
    public void Migration_KeepsReturnMonthRevenueAndNewPolicy_LossClearsThem()
    {
        var o = PortfolioOccurrence.Create(Target(),
            Details(OccurrenceCategory.PlanMigration, back: new DateOnly(2026, 12, 15), revenue: 240.456m, replacement: " 999 "), null, null).Value;

        Assert.Equal((new DateOnly(2026, 12, 1), 240.46m, "999"), (o.ExpectedReturnMonth!.Value, o.ExpectedRevenue!.Value, o.ReplacementPolicyNumber));

        o.Update(Details(OccurrenceCategory.CancelledByClient, back: new DateOnly(2026, 12, 1), revenue: 10m, replacement: "999"), "João");

        Assert.Equal((OccurrenceImpact.Loss, (DateOnly?)null, (decimal?)null, (string?)null, "João"),
            (o.Impact, o.ExpectedReturnMonth, o.ExpectedRevenue, o.ReplacementPolicyNumber, o.UpdatedByName));
    }

    [Fact]
    public void Validates_ReturnBeforeExit_NegativeRevenue_LongDescription_AndHolder()
    {
        Assert.Equal(OccurrenceErrors.ReturnBeforeExit,
            PortfolioOccurrence.Create(Target(), Details(OccurrenceCategory.PlanMigration, back: new DateOnly(2026, 10, 1)), null, null).Error);
        Assert.Equal(OccurrenceErrors.NegativeRevenue,
            PortfolioOccurrence.Create(Target(), Details(OccurrenceCategory.PlanMigration, revenue: -1), null, null).Error);
        Assert.Equal(OccurrenceErrors.DescriptionTooLong, PortfolioOccurrence.Create(Target(),
            Details(OccurrenceCategory.Other) with { Description = new string('x', PortfolioOccurrence.MaxDescription + 1) }, null, null).Error);
        Assert.Equal(OccurrenceErrors.HolderRequired,
            PortfolioOccurrence.Create(Target() with { HolderName = " " }, Details(OccurrenceCategory.Other), null, null).Error);
    }

    [Fact]
    public void Matcher_ById_ThenByCpfPolicyAndMonthWindow()
    {
        var marked = Guid.NewGuid();
        var byId = PortfolioOccurrence.Create(Target("1", changeId: marked), Details(OccurrenceCategory.Death), null, null).Value;
        // Marcada antes de importar (outubro), sem saber ainda o numero da apolice.
        var before = PortfolioOccurrence.Create(Target(null, cpf: "11144477735"), Details(OccurrenceCategory.PlanMigration, month: new DateOnly(2026, 10, 1)), null, null).Value;
        var otherPolicy = PortfolioOccurrence.Create(Target("555", cpf: "39053344705"), Details(OccurrenceCategory.NonPayment), null, null).Value;
        var tooOld = PortfolioOccurrence.Create(Target("7", cpf: "71428793860"), Details(OccurrenceCategory.NonPayment, month: new DateOnly(2026, 6, 1)), null, null).Value;

        var changes = new[]
        {
            new ChangeRef(marked, Insurer, Nov, "52998224725", "1"),
            new ChangeRef(Guid.NewGuid(), Insurer, Nov, "11144477735", "000888"),
            new ChangeRef(Guid.NewGuid(), Insurer, Nov, "39053344705", "556"),
            new ChangeRef(Guid.NewGuid(), Insurer, Nov, "71428793860", "7"),
        };

        var match = OccurrenceMatcher.Match(changes, [byId, before, otherPolicy, tooOld]);

        Assert.Same(byId, match[changes[0].Id]);
        Assert.Same(before, match[changes[1].Id]);
        Assert.False(match.ContainsKey(changes[2].Id)); // outra apolice do mesmo CPF
        Assert.False(match.ContainsKey(changes[3].Id)); // marcada 5 meses antes
    }

    [Fact]
    public void Matcher_OneOccurrenceExplainsOneChange_AndCpfLabelMatchesAnyPolicy()
    {
        var o = PortfolioOccurrence.Create(Target("123"), Details(OccurrenceCategory.CancelledByClient), null, null).Value;
        var first = new ChangeRef(Guid.NewGuid(), Insurer, Nov, "52998224725", "CPF 529.982.247-25 · 01/02/2020");
        var second = new ChangeRef(Guid.NewGuid(), Insurer, Nov, "52998224725", "123");

        var match = OccurrenceMatcher.Match([first, second], [o]);

        Assert.Single(match);
    }
}
