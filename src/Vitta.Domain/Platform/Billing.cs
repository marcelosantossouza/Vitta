using Vitta.Domain.Common;

namespace Vitta.Domain.Platform;

// Cobranca das assinaturas (#19). O gateway (Asaas, depois talvez Stripe) fica atras de uma interface na Application;
// aqui ficam so as regras: assinatura da corretora, faturas, atraso -> aviso -> so leitura (nunca apaga dados).

/// <summary>Forma de pagamento. Indefinida = a corretora escolhe na pagina do gateway (Pix, boleto ou cartao).</summary>
public enum PaymentMethod
{
    Undefined = 0,
    Pix = 1,
    Boleto = 2,
    CreditCard = 3,
}

public enum SubscriptionStatus
{
    Active = 0,
    Overdue = 1,
    Canceled = 2,
}

public enum InvoiceStatus
{
    Pending = 0,
    Paid = 1,
    Overdue = 2,
    Canceled = 3,
    Refunded = 4,
}

public enum InvoiceKind
{
    Subscription = 0,
    Setup = 1,
}

/// <summary>O que a corretora pode fazer: sem assinatura (nao cobra), em dia, em atraso (aviso), so leitura ou cancelada.</summary>
public enum BillingState
{
    None = 0,
    Ok = 1,
    Warning = 2,
    ReadOnly = 3,
    Canceled = 4,
}

/// <summary>Regras da cobranca, editaveis na area da Vitta (nota fiscal ainda sem CNPJ: fica desligada).</summary>
/// <param name="ReadOnlyAfterDays">Dias de atraso ate o sistema ficar so leitura.</param>
/// <param name="ServiceInvoiceEnabled">Emitir nota fiscal de servico pelo gateway quando o pagamento entra.</param>
/// <param name="MunicipalServiceCode">Codigo do servico na prefeitura (ex.: 01.07 / 1.07 - suporte tecnico, licenciamento).</param>
/// <param name="IssRate">Aliquota de ISS em % (0 a 10).</param>
public sealed record BillingSettings(
    int ReadOnlyAfterDays, bool ServiceInvoiceEnabled, string? ServiceDescription, string? MunicipalServiceCode, decimal IssRate, string? ServiceInvoiceNotes)
{
    public static readonly BillingSettings Default = new(
        10, false, "Licença de uso do software Vitta: gestão de carteira para corretoras de seguros", null, 0m, null);

    public Result Validate()
    {
        if (ReadOnlyAfterDays is < 1 or > 90)
        {
            return Error.Validation("Billing.ReadOnlyDays", "Dias até o modo só leitura: de 1 a 90.");
        }

        if (IssRate is < 0 or > 10)
        {
            return Error.Validation("Billing.Iss", "Alíquota de ISS: de 0% a 10%.");
        }

        if (ServiceInvoiceEnabled && string.IsNullOrWhiteSpace(ServiceDescription))
        {
            return Error.Validation("Billing.ServiceDescription", "Descreva o serviço da nota fiscal.");
        }

        return Result.Success();
    }

    public BillingSettings Normalized() => this with
    {
        ServiceDescription = Clean(ServiceDescription, 500),
        MunicipalServiceCode = Clean(MunicipalServiceCode, 30),
        ServiceInvoiceNotes = Clean(ServiceInvoiceNotes, 500),
        IssRate = Math.Round(IssRate, 2),
    };

    private static string? Clean(string? value, int max)
    {
        var v = (value ?? string.Empty).Trim();
        return v.Length == 0 ? null : v[..Math.Min(v.Length, max)];
    }
}

public static class BillingErrors
{
    public static readonly Error NotConfigured =
        Error.Conflict("Billing.NotConfigured", "A cobrança ainda não está configurada na Vitta. Fale com a equipe da Vitta.");
    public static readonly Error AlreadyActive = Error.Conflict("Billing.AlreadyActive", "A assinatura já está ativa.");
    public static readonly Error NoSubscription = Error.NotFound("Billing.NoSubscription", "Esta corretora não tem assinatura.");
    public static readonly Error InvalidDocument = Error.Validation("Billing.Document", "Informe um CPF ou CNPJ válido.");
    public static readonly Error ReadOnly = Error.Forbidden(
        "Billing.ReadOnly", "Pagamento em atraso: o sistema está só leitura. Seus dados estão guardados; regularize em Meu plano para voltar a editar.");
    public static readonly Error CanceledReadOnly = Error.Forbidden(
        "Billing.Canceled", "Assinatura cancelada: o sistema está só leitura. Seus dados estão guardados; reative em Meu plano.");
    public static readonly Error AccountCanceled = Error.Forbidden(
        "Account.Canceled", "Conta cancelada: o sistema está só leitura. Seus dados estão guardados e dá para exportar; para voltar a usar, fale com a Vitta.");
    public static Error Gateway(string message) => Error.Conflict("Billing.Gateway", $"O gateway de pagamento recusou: {message}");
}

/// <summary>CPF/CNPJ do pagador (so digitos, com digito verificador).</summary>
public static class TaxDocument
{
    public static string? Normalize(string? value)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
        return digits.Length switch
        {
            11 when ValidCpf(digits) => digits,
            14 when ValidCnpj(digits) => digits,
            _ => null,
        };
    }

    public static string Mask(string digits) => digits.Length switch
    {
        11 => $"***.{digits[3..6]}.{digits[6..9]}-**",
        14 => $"{digits[..2]}.{digits[2..5]}.{digits[5..8]}/{digits[8..12]}-{digits[12..]}",
        _ => digits,
    };

    private static bool ValidCpf(string d)
    {
        if (d.Distinct().Count() == 1)
        {
            return false;
        }

        int Digit(int len)
        {
            var sum = 0;
            for (var i = 0; i < len; i++)
            {
                sum += (d[i] - '0') * (len + 1 - i);
            }

            var r = sum * 10 % 11;
            return r == 10 ? 0 : r;
        }

        return Digit(9) == d[9] - '0' && Digit(10) == d[10] - '0';
    }

    private static bool ValidCnpj(string d)
    {
        if (d.Distinct().Count() == 1)
        {
            return false;
        }

        int Digit(int len)
        {
            int[] weights = len == 12 ? [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2] : [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
            var sum = 0;
            for (var i = 0; i < len; i++)
            {
                sum += (d[i] - '0') * weights[i];
            }

            var r = sum % 11;
            return r < 2 ? 0 : 11 - r;
        }

        return Digit(12) == d[12] - '0' && Digit(13) == d[13] - '0';
    }
}

/// <summary>Assinatura de uma corretora no gateway (uma por corretora; cancelada pode ser reativada).</summary>
public sealed class Subscription : Entity
{
    private Subscription() { } // EF

    public Guid TenantId { get; private set; }

    /// <summary>"asaas" ou "simulado".</summary>
    public string Gateway { get; private set; } = string.Empty;

    public string CustomerId { get; private set; } = string.Empty;
    public string? ExternalId { get; private set; }

    /// <summary>CPF/CNPJ do pagador (so digitos).</summary>
    public string TaxId { get; private set; } = string.Empty;

    public PaymentMethod Method { get; private set; }
    public BillingCycle Cycle { get; private set; }

    /// <summary>Valor de cada cobranca (mensal ou anual).</summary>
    public decimal Amount { get; private set; }

    public SubscriptionStatus Status { get; private set; }
    public DateOnly? NextDueDate { get; private set; }

    /// <summary>Vencimento da fatura em atraso mais antiga.</summary>
    public DateOnly? OverdueSince { get; private set; }

    public bool SetupCharged { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public string? CancelReason { get; private set; }

    public static Subscription Create(Guid tenantId, string gateway, string customerId, string taxId, DateTimeOffset now) =>
        new() { TenantId = tenantId, Gateway = gateway, CustomerId = customerId, TaxId = taxId, StartedAt = now, Status = SubscriptionStatus.Canceled };

    /// <summary>Assinatura criada (ou recriada) no gateway.</summary>
    public void Start(string externalId, PaymentMethod method, BillingCycle cycle, decimal amount, DateOnly nextDueDate, DateTimeOffset now)
    {
        ExternalId = externalId;
        Method = method;
        Cycle = cycle;
        Amount = amount;
        NextDueDate = nextDueDate;
        Status = SubscriptionStatus.Active;
        OverdueSince = null;
        CanceledAt = null;
        CancelReason = null;
        StartedAt = now;
        Touch();
    }

    public void UseCustomer(string customerId, string taxId)
    {
        CustomerId = customerId;
        TaxId = taxId;
        Touch();
    }

    public void MarkSetupCharged()
    {
        SetupCharged = true;
        Touch();
    }

    public void ChangeAmount(decimal amount)
    {
        Amount = amount;
        Touch();
    }

    public void SetNextDueDate(DateOnly? date)
    {
        NextDueDate = date;
        Touch();
    }

    /// <summary>Recalcula a situacao pela fatura vencida mais antiga (nula = em dia).</summary>
    public void Reconcile(DateOnly? oldestOverdue)
    {
        if (Status == SubscriptionStatus.Canceled)
        {
            return;
        }

        Status = oldestOverdue is null ? SubscriptionStatus.Active : SubscriptionStatus.Overdue;
        OverdueSince = oldestOverdue;
        Touch();
    }

    public void Cancel(string? reason, DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Canceled)
        {
            return;
        }

        Status = SubscriptionStatus.Canceled;
        CanceledAt = now;
        CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()[..Math.Min(reason.Trim().Length, 300)];
        Touch();
    }

    public int DaysOverdue(DateOnly today) => OverdueSince is { } since ? Math.Max(0, today.DayNumber - since.DayNumber) : 0;

    public BillingState State(DateOnly today, int readOnlyAfterDays) => Status switch
    {
        SubscriptionStatus.Canceled => BillingState.Canceled,
        SubscriptionStatus.Overdue when DaysOverdue(today) >= readOnlyAfterDays => BillingState.ReadOnly,
        SubscriptionStatus.Overdue => BillingState.Warning,
        _ => BillingState.Ok,
    };

    /// <summary>Equivalente mensal (receita recorrente): anual / 12.</summary>
    public decimal MonthlyEquivalent => Cycle == BillingCycle.Annual ? Math.Round(Amount / 12m, 2) : Amount;

    public static bool Blocks(BillingState state) => state is BillingState.ReadOnly or BillingState.Canceled;
}

/// <summary>Fatura (cobranca no gateway): mensalidade/anuidade ou implantacao.</summary>
public sealed class Invoice : Entity
{
    private Invoice() { } // EF

    public Guid TenantId { get; private set; }
    public string ExternalId { get; private set; } = string.Empty;
    public string? SubscriptionExternalId { get; private set; }
    public InvoiceKind Kind { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public DateOnly DueDate { get; private set; }
    public InvoiceStatus Status { get; private set; }
    public PaymentMethod Method { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>Pagina do gateway para pagar (Pix, boleto ou cartao). O Vitta nunca ve dados de cartao.</summary>
    public string? PayUrl { get; private set; }

    public string? ServiceInvoiceId { get; private set; }
    public string? ServiceInvoiceUrl { get; private set; }

    public static Invoice Create(Guid tenantId, string externalId, string? subscriptionExternalId, InvoiceKind kind, string description) =>
        new()
        {
            TenantId = tenantId, ExternalId = externalId, SubscriptionExternalId = subscriptionExternalId, Kind = kind,
            Description = description.Length > 200 ? description[..200] : description,
        };

    /// <summary>Aplica o que o gateway informou. Devolve true se a situacao mudou.</summary>
    public bool Apply(InvoiceStatus status, decimal amount, DateOnly dueDate, PaymentMethod method, string? payUrl, DateTimeOffset? paidAt)
    {
        var changed = Status != status;
        Status = status;
        Amount = amount;
        DueDate = dueDate;
        Method = method;
        PayUrl = payUrl ?? PayUrl;
        PaidAt = status == InvoiceStatus.Paid ? paidAt ?? PaidAt ?? DateTimeOffset.UtcNow : PaidAt;
        Touch();
        return changed;
    }

    public void SetServiceInvoice(string id, string? url)
    {
        ServiceInvoiceId = id;
        ServiceInvoiceUrl = url;
        Touch();
    }
}
