using Vitta.Application.Features.Portfolio.Analytics;
using Vitta.Domain.Portfolio;

namespace Vitta.Application.UnitTests;

public class PortfolioAnalyticsTests
{
    private static readonly Guid Mag = Guid.NewGuid();
    private static readonly Guid Icatu = Guid.NewGuid();
    private static readonly DateOnly Sep = new(2026, 9, 1), Oct = new(2026, 10, 1), Nov = new(2026, 11, 1);
    private static readonly DateOnly Today = new(2026, 12, 12);

    private static PortfolioRow Row(string number, string name, string cpf, decimal premium, decimal? commission = null, DateOnly? start = null, string product = "Vida") =>
        new(number, name, cpf, product, premium, "ATIVA") { CommissionAmount = commission, StartDate = start };

    private static AnalyticsImport Import(Guid insurer, DateOnly month, PortfolioRow[] rows, AnalyticsImport? previous = null)
    {
        var changes = previous is null ? [] : PortfolioReconciler.Reconcile(previous.Rows, rows);
        return new AnalyticsImport(Guid.NewGuid(), insurer, month, rows, changes.ToList());
    }

    private static PortfolioOccurrence Occurrence(Guid changeId, string cpf, OccurrenceCategory category, DateOnly? back = null, decimal? revenue = null) =>
        PortfolioOccurrence.Create(new OccurrenceTarget(null, "x", cpf, Mag, null, null, changeId),
            new OccurrenceDetails(category, null, null, Nov, back, revenue, null, null), null, "Marina").Value;

    /// <summary>MAG em out e nov; Icatu so em set (some depois de 2 meses sem importacao).</summary>
    private static (AnalyticsData Data, AnalyticsImport Nov) Scenario()
    {
        var oct = Import(Mag, Oct, [
            Row("1", "Ana", "52998224725", 100, 20, new DateOnly(2015, 12, 20)),
            Row("2", "Bia", "11144477735", 200, 40, new DateOnly(2020, 3, 1)),
            Row("3", "Caio", "39053344705", 50, 10, new DateOnly(2024, 1, 10)),
            Row("4", "Duda", "71428793860", 80, 16, new DateOnly(2025, 6, 1)),
        ]);
        var nov = Import(Mag, Nov, [
            Row("1", "Ana", "52998224725", 100, 20, new DateOnly(2015, 12, 20)),
            Row("5", "Eva", "86288366757", 300, 60, new DateOnly(2026, 11, 1), "Previdência"),
        ], oct);
        var sep = Import(Icatu, Sep, [Row("9", "Ivo", "15350946056", 1000, 100)]);
        var left = nov.Changes.Where(c => c.Type == PortfolioChangeType.Left).ToDictionary(c => c.HolderName);
        var occurrences = new[]
        {
            Occurrence(left["Bia"].Id, "11144477735", OccurrenceCategory.PlanMigration, Today.AddDays(-11) /* dez */, 80m),
            Occurrence(left["Caio"].Id, "39053344705", OccurrenceCategory.CancelledByClient),
        };
        var data = new AnalyticsData([sep, oct, nov], occurrences, new Dictionary<Guid, string> { [Mag] = "MAG", [Icatu] = "Icatu" },
            new Dictionary<string, Guid> { ["52998224725"] = Guid.NewGuid() });
        return (data, nov);
    }

    [Fact]
    public void MonthTotals_TicketAndCommission_CarryOtherInsurerForTwoMonthsOnly()
    {
        var m = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today);

        Assert.Equal(Nov, m.CurrentMonth);
        Assert.Equal([Sep, Oct, Nov], m.Series.Select(s => s.Month));
        // Outubro: MAG de outubro + Icatu de setembro (repetida).
        var oct = m.Series[1];
        Assert.Equal((5, 1430m, 186m, 286m, "Icatu"), (oct.Policies, oct.Premium, oct.Commission!.Value, oct.AverageTicket, oct.CarriedInsurers.Single()));
        // Novembro: Icatu ainda vale (2 meses); MAG de novembro.
        Assert.Equal((3, 1400m, 180m), (m.Current!.Policies, m.Current.Premium, m.Current.Commission!.Value));
        Assert.Equal(m.Series[1], m.Previous);
    }

    [Fact]
    public void Exits_SplitRealLossDeferralAndUnexplained_WithTheirCommission()
    {
        var c = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today).Current!;

        Assert.Equal((1, 3, 1, 1, 1), (c.Entered, c.Left, c.LeftLoss, c.LeftDeferred, c.LeftUnexplained));
        Assert.Equal((10m, 40m, 16m, 60m), (c.LostCommission, c.DeferredCommission, c.UnexplainedCommission, c.EnteredCommission));
    }

    [Fact]
    public void ExitsByCategory_NextMonthReturn_AndProjection()
    {
        var m = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today);

        Assert.Contains(m.ExitsByCategory, g => g is { Category: OccurrenceCategory.PlanMigration, Impact: OccurrenceImpact.Deferral, Count: 1, Commission: 40m });
        Assert.Contains(m.ExitsByCategory, g => g is { Category: null, Count: 1 });
        var next = m.NextMonth!;
        Assert.Equal((new DateOnly(2026, 12, 1), 1, 80m, 260m), (next.Month, next.Returning, next.Expected, next.Projected!.Value));
    }

    [Fact]
    public void Rankings_Shares_AndAnniversaries()
    {
        var m = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today);

        Assert.Equal("commission", m.RankedBy);
        Assert.Equal(["Ivo", "Eva", "Ana"], m.TopClients.Select(c => c.Name));
        Assert.NotNull(m.TopClients.Single(c => c.Name == "Ana").ClientId);
        Assert.Empty(m.BottomClients); // so 3 clientes: todos ja estao entre os maiores
        Assert.Equal(("Icatu", 55.6m), (m.ByInsurer[0].Label, m.ByInsurer[0].Percent));
        Assert.Contains(m.ByProduct, p => p.Label == "Previdência");
        Assert.Equal("Ana", m.Oldest[0].HolderName);
        Assert.Equal("Eva", m.Newest[0].HolderName);
        var birthday = Assert.Single(m.Anniversaries);
        Assert.Equal(("Ana", new DateOnly(2026, 12, 20), 11), (birthday.HolderName, birthday.Date, birthday.Years));
    }

    [Fact]
    public void InsurerFilter_AndNoData()
    {
        var mag = PortfolioMetricsCalculator.Compute(Scenario().Data, Mag, 12, Today);
        Assert.Equal([Oct, Nov], mag.Series.Select(s => s.Month));
        Assert.Equal(400m, mag.Current!.Premium);
        Assert.Equal(100m, Assert.Single(mag.ByInsurer).Percent);

        Assert.False(PortfolioMetricsCalculator.Compute(Scenario().Data, Guid.NewGuid(), 6, Today).HasData);
    }

    [Fact]
    public void Facts_ForTheAi_HaveNumbersButNoNamesOrCpf()
    {
        var m = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today);

        var facts = PortfolioAnalysisFacts.Build(m, Today);

        Assert.Contains("1 perda(s) real(is), 1 adiamento(s), 1 sem explicação", facts);
        Assert.Contains("Cliente 1", facts);
        Assert.Contains("80,00", facts); // receita esperada em dezembro
        foreach (var secret in new[] { "Ana", "Eva", "Ivo", "52998224725", "529.982" })
        {
            Assert.DoesNotContain(secret, facts);
        }
    }

    [Fact]
    public void Email_ShowsAiCommentaryAndRealNames_OrOnlyNumbersWithoutAi()
    {
        var m = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today);
        var analysis = PortfolioAnalysis.Create(AnalysisTrigger.Weekly, Nov, PortfolioMetricsJson.Write(m), DateTimeOffset.UtcNow, null);
        analysis.SetCommentary("A carteira caiu, mas uma saída é <adiamento>.", ["Entrou a Eva"], ["Explique a saída sem motivo"], "fake/m");

        var email = PortfolioAnalysisEmail.Build(["dono@x.com"], "ARG", analysis, m, "https://arg.vitta");

        Assert.Contains("&lt;adiamento&gt;", email.Html);
        Assert.Contains("Ivo", email.Html);
        Assert.Contains("Pontos de atenção", email.Html);
        Assert.DoesNotContain("52998224725", email.Html);
        Assert.StartsWith("Vitta · Análise da carteira de nov/2026", email.Subject);

        var bare = PortfolioAnalysis.Create(AnalysisTrigger.Weekly, Nov, "{}", DateTimeOffset.UtcNow, null);
        Assert.Contains("não ficou pronto", PortfolioAnalysisEmail.Build(["dono@x.com"], "ARG", bare, m, null).Html);
    }

    [Fact]
    public void MetricsJson_RoundTrips()
    {
        var m = PortfolioMetricsCalculator.Compute(Scenario().Data, null, 6, Today);
        var back = PortfolioMetricsJson.Read(PortfolioMetricsJson.Write(m))!;

        Assert.Equal(m.Current, back.Current! with { CarriedInsurers = m.Current!.CarriedInsurers });
        Assert.Equal(m.ExitsByCategory.Count, back.ExitsByCategory.Count);
        Assert.Null(PortfolioMetricsJson.Read("não é json"));
    }

    // ---------- Quando sai ----------

    private static readonly DateTimeOffset Now = new(2026, 12, 9, 15, 0, 0, TimeSpan.Zero); // quarta, 12h em Brasilia
    private static readonly DateTime Local = new(2026, 12, 9, 12, 0, 0);

    [Fact]
    public void Schedule_WaitsQuietPeriod_ThenSendsOncePerChangeBatch()
    {
        var sentMonday = new DateTimeOffset(2026, 12, 7, 11, 0, 0, TimeSpan.Zero);
        var seen = sentMonday.AddHours(-1);

        Assert.Null(PortfolioAnalysisSchedule.Decide(Now, Local, Now.AddMinutes(-10), sentMonday, seen)); // ainda mexendo
        Assert.Equal(AnalysisTrigger.Changes, PortfolioAnalysisSchedule.Decide(Now, Local, Now.AddMinutes(-31), sentMonday, seen));
        Assert.Null(PortfolioAnalysisSchedule.Decide(Now, Local, seen, sentMonday, seen)); // nada novo
        Assert.Null(PortfolioAnalysisSchedule.Decide(Now, Local, null, null, null)); // sem importacao
    }

    [Fact]
    public void Schedule_WeeklyOnMondayMorning_AndCatchesUpLater()
    {
        var lastWeek = new DateTimeOffset(2026, 11, 30, 11, 0, 0, TimeSpan.Zero);
        var data = lastWeek.AddDays(-3);
        var monday7 = new DateTime(2026, 12, 7, 7, 59, 0);
        var monday8 = new DateTime(2026, 12, 7, 8, 0, 0);

        Assert.Null(PortfolioAnalysisSchedule.Decide(new DateTimeOffset(monday7.AddHours(3), TimeSpan.Zero), monday7, data, lastWeek, data));
        Assert.Equal(AnalysisTrigger.Weekly, PortfolioAnalysisSchedule.Decide(new DateTimeOffset(monday8.AddHours(3), TimeSpan.Zero), monday8, data, lastWeek, data));
        // Servidor fora na segunda: sai na quarta.
        Assert.Equal(AnalysisTrigger.Weekly, PortfolioAnalysisSchedule.Decide(Now, Local, data, lastWeek, data));
        // Ja saiu nesta semana (segunda 9h).
        Assert.Null(PortfolioAnalysisSchedule.Decide(Now, Local, data, new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), data));
    }

    [Fact]
    public void Schedule_FirstRun_OnlyForRecentChanges()
    {
        Assert.Equal(AnalysisTrigger.Weekly, PortfolioAnalysisSchedule.Decide(Now, Local, Now.AddDays(-30), null, null)); // nunca saiu: semanal
        var mondayNight = new DateTime(2026, 12, 7, 7, 0, 0);
        var at = new DateTimeOffset(mondayNight.AddHours(3), TimeSpan.Zero);
        Assert.Null(PortfolioAnalysisSchedule.Decide(at, mondayNight, at.AddDays(-30), at.AddDays(-1), null));
    }
}
