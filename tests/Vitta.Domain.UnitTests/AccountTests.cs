using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.Domain.UnitTests;

/// <summary>Pronto para vender (#20): cancelamento da conta e registro do aceite dos termos.</summary>
public class AccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cancel_KeepsFirstDate_TrimsReason_ReactivateClears()
    {
        var t = Tenant.Create("Teste", "teste").Value;
        t.Cancel("  " + new string('x', 600) + "  ", Now);
        Assert.True(t.IsCanceled);
        Assert.Equal(500, t.CancelReason!.Length);

        t.Cancel("outro", Now.AddDays(3));
        Assert.Equal(Now, t.CanceledAt); // cancelar de novo nao muda a data

        t.Reactivate();
        Assert.False(t.IsCanceled);
        Assert.Null(t.CancelReason);

        t.Cancel("   ", Now);
        Assert.Null(t.CancelReason);
    }

    [Fact]
    public void Acceptance_RecordsCurrentVersion_AllDocuments_AndCutsLongFields()
    {
        var a = LegalAcceptance.Create(Guid.NewGuid(), null, " Bia@SolMar.test ", "cadastro", Now, new string('1', 80), new string('u', 400));
        Assert.Equal("bia@solmar.test", a.Email);
        Assert.Equal(LegalDocuments.CurrentVersion, a.Version);
        Assert.Equal("termos,privacidade,tratamento-de-dados", a.Documents);
        Assert.Equal(64, a.Ip!.Length);
        Assert.Equal(300, a.UserAgent!.Length);
        Assert.Null(LegalAcceptance.Create(null, null, "a@b.c", "proposta", Now, " ", null).Ip);
    }
}
