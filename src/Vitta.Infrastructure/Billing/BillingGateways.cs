using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Platform;

namespace Vitta.Infrastructure.Billing;

/// <summary>
/// Cobranca (secao "Billing"). As chaves ficam so no .env: ASAAS_API_KEY, ASAAS_WEBHOOK_TOKEN e ASAAS_ENVIRONMENT (sandbox ou production).
/// Sem chave: <see cref="Simulated"/> liga o gateway simulado (desenvolvimento/testes); senao a cobranca fica desligada.
/// </summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    public bool Simulated { get; init; }
    public AsaasOptions Asaas { get; init; } = new();
}

public sealed class AsaasOptions
{
    public string? ApiKey { get; init; }
    public string? WebhookToken { get; init; }

    /// <summary>"sandbox" (padrao) ou "production".</summary>
    public string Environment { get; init; } = "sandbox";

    /// <summary>Opcional: troca o endereco da API (padrao pelo ambiente).</summary>
    public string? BaseUrl { get; init; }

    public bool Production => string.Equals(Environment, "production", StringComparison.OrdinalIgnoreCase);

    public string EffectiveBaseUrl =>
        (string.IsNullOrWhiteSpace(BaseUrl) ? Production ? "https://api.asaas.com/v3/" : "https://api-sandbox.asaas.com/v3/" : BaseUrl).TrimEnd('/') + "/";
}

/// <summary>Sem chave do gateway e fora do modo simulado: nada e cobrado.</summary>
internal sealed class DisabledPaymentGateway : IPaymentGateway
{
    public string Name => "desligado";
    public BillingMode Mode => BillingMode.Disabled;

    private static PaymentGatewayException Off() => new("cobrança desligada (sem ASAAS_API_KEY no .env)");

    public Task<string> CreateCustomerAsync(GatewayCustomer customer, CancellationToken ct = default) => throw Off();
    public Task<string> CreateSubscriptionAsync(GatewaySubscriptionRequest request, CancellationToken ct = default) => throw Off();
    public Task UpdateSubscriptionAmountAsync(string subscriptionId, decimal amount, CancellationToken ct = default) => throw Off();
    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct = default) => throw Off();
    public Task<GatewayCharge> CreateChargeAsync(GatewayChargeRequest request, CancellationToken ct = default) => throw Off();
    public Task<IReadOnlyList<GatewayCharge>> ListSubscriptionChargesAsync(string subscriptionId, CancellationToken ct = default) => throw Off();
    public Task<GatewayServiceInvoice?> IssueServiceInvoiceAsync(ServiceInvoiceRequest request, CancellationToken ct = default) => throw Off();
}

/// <summary>Gateway de mentira (desenvolvimento e testes): cria ids e cobrancas em memoria; nada sai do servidor.</summary>
internal sealed class SimulatedPaymentGateway : IPaymentGateway, ISimulatedGateway
{
    private readonly ConcurrentDictionary<string, List<GatewayCharge>> _bySubscription = new();

    public string Name => "simulado";
    public BillingMode Mode => BillingMode.Simulated;

    private static string NewId(string prefix) => $"{prefix}_sim{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}";

    public Task<string> CreateCustomerAsync(GatewayCustomer customer, CancellationToken ct = default) => Task.FromResult(NewId("cus"));

    public Task<string> CreateSubscriptionAsync(GatewaySubscriptionRequest r, CancellationToken ct = default)
    {
        var id = NewId("sub");
        var first = new GatewayCharge(NewId("pay"), id, r.CustomerId, r.ExternalReference, InvoiceStatus.Pending, r.Amount, r.NextDueDate, r.Method, null, null, r.Description);
        _bySubscription[id] = [first];
        return Task.FromResult(id);
    }

    public Task UpdateSubscriptionAmountAsync(string subscriptionId, decimal amount, CancellationToken ct = default) => Task.CompletedTask;

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct = default) => Task.CompletedTask;

    public Task<GatewayCharge> CreateChargeAsync(GatewayChargeRequest r, CancellationToken ct = default) =>
        Task.FromResult(new GatewayCharge(NewId("pay"), null, r.CustomerId, r.ExternalReference, InvoiceStatus.Pending, r.Amount, r.DueDate, r.Method, null, null, r.Description));

    public Task<IReadOnlyList<GatewayCharge>> ListSubscriptionChargesAsync(string subscriptionId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<GatewayCharge>>(_bySubscription.TryGetValue(subscriptionId, out var list) ? list : []);

    public Task<GatewayServiceInvoice?> IssueServiceInvoiceAsync(ServiceInvoiceRequest request, CancellationToken ct = default) =>
        Task.FromResult<GatewayServiceInvoice?>(new GatewayServiceInvoice(NewId("inv"), null));

    public GatewayCharge Simulate(GatewayCharge current, InvoiceStatus status) =>
        current with { Status = status, PaidAt = status == InvoiceStatus.Paid ? DateTimeOffset.UtcNow : null };
}

/// <summary>Asaas (https://docs.asaas.com): clientes, assinaturas, cobrancas avulsas e nota fiscal de servico.</summary>
internal sealed class AsaasPaymentGateway(HttpClient http, AsaasOptions options) : IPaymentGateway
{
    public string Name => "asaas";
    public BillingMode Mode => options.Production ? BillingMode.Production : BillingMode.Sandbox;

    public async Task<string> CreateCustomerAsync(GatewayCustomer c, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["name"] = c.Name,
            ["cpfCnpj"] = c.TaxId,
            ["email"] = c.Email,
            ["mobilePhone"] = c.Phone is null ? null : new string(c.Phone.Where(char.IsDigit).ToArray()),
            ["externalReference"] = c.ExternalReference,
            ["notificationDisabled"] = false,
        };
        return (await SendAsync(HttpMethod.Post, "customers", body, ct))["id"]!.GetValue<string>();
    }

    public async Task<string> CreateSubscriptionAsync(GatewaySubscriptionRequest r, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["customer"] = r.CustomerId,
            ["billingType"] = AsaasMapping.BillingType(r.Method),
            ["value"] = r.Amount,
            ["nextDueDate"] = r.NextDueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["cycle"] = r.Cycle == BillingCycle.Annual ? "YEARLY" : "MONTHLY",
            ["description"] = r.Description,
            ["externalReference"] = r.ExternalReference,
        };
        return (await SendAsync(HttpMethod.Post, "subscriptions", body, ct))["id"]!.GetValue<string>();
    }

    public Task UpdateSubscriptionAmountAsync(string subscriptionId, decimal amount, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"subscriptions/{Uri.EscapeDataString(subscriptionId)}", new JsonObject { ["value"] = amount, ["updatePendingPayments"] = true }, ct);

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"subscriptions/{Uri.EscapeDataString(subscriptionId)}", null, ct);

    public async Task<GatewayCharge> CreateChargeAsync(GatewayChargeRequest r, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["customer"] = r.CustomerId,
            ["billingType"] = AsaasMapping.BillingType(r.Method),
            ["value"] = r.Amount,
            ["dueDate"] = r.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["description"] = r.Description,
            ["externalReference"] = r.ExternalReference,
        };
        return AsaasMapping.Charge((await SendAsync(HttpMethod.Post, "payments", body, ct)).AsObject(), null);
    }

    public async Task<IReadOnlyList<GatewayCharge>> ListSubscriptionChargesAsync(string subscriptionId, CancellationToken ct = default)
    {
        var page = await SendAsync(HttpMethod.Get, $"subscriptions/{Uri.EscapeDataString(subscriptionId)}/payments", null, ct);
        return page["data"] is JsonArray data ? data.OfType<JsonObject>().Select(p => AsaasMapping.Charge(p, null)).ToList() : [];
    }

    public async Task<GatewayServiceInvoice?> IssueServiceInvoiceAsync(ServiceInvoiceRequest r, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["payment"] = r.ChargeId,
            ["serviceDescription"] = r.Description,
            ["observations"] = r.Notes ?? string.Empty,
            ["value"] = r.Amount,
            ["deductions"] = 0,
            ["effectiveDate"] = r.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["municipalServiceCode"] = r.MunicipalServiceCode,
            ["municipalServiceName"] = r.Description.Length > 250 ? r.Description[..250] : r.Description,
            ["taxes"] = new JsonObject { ["retainIss"] = false, ["iss"] = r.IssRate, ["cofins"] = 0, ["csll"] = 0, ["inss"] = 0, ["ir"] = 0, ["pis"] = 0 },
        };
        var nf = await SendAsync(HttpMethod.Post, "invoices", body, ct);
        return new GatewayServiceInvoice(nf["id"]!.GetValue<string>(), nf["pdfUrl"]?.GetValue<string>());
    }

    private async Task<JsonNode> SendAsync(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new PaymentGatewayException(AsaasMapping.ErrorMessage(text, (int)response.StatusCode));
        }

        return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text) ?? new JsonObject();
    }
}

internal static class AsaasMapping
{
    public static string BillingType(PaymentMethod m) => m switch
    {
        PaymentMethod.Pix => "PIX",
        PaymentMethod.Boleto => "BOLETO",
        PaymentMethod.CreditCard => "CREDIT_CARD",
        _ => "UNDEFINED",
    };

    public static PaymentMethod Method(string? billingType) => billingType switch
    {
        "PIX" => PaymentMethod.Pix,
        "BOLETO" => PaymentMethod.Boleto,
        "CREDIT_CARD" or "DEBIT_CARD" => PaymentMethod.CreditCard,
        _ => PaymentMethod.Undefined,
    };

    public static InvoiceStatus Status(string? status, string? eventName) => eventName == "PAYMENT_DELETED"
        ? InvoiceStatus.Canceled
        : status switch
        {
            "RECEIVED" or "CONFIRMED" or "RECEIVED_IN_CASH" or "DUNNING_RECEIVED" => InvoiceStatus.Paid,
            "OVERDUE" or "DUNNING_REQUESTED" => InvoiceStatus.Overdue,
            "REFUNDED" or "REFUND_REQUESTED" or "REFUND_IN_PROGRESS" or "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" or "AWAITING_CHARGEBACK_REVERSAL" => InvoiceStatus.Refunded,
            "DELETED" => InvoiceStatus.Canceled,
            _ => InvoiceStatus.Pending,
        };

    public static GatewayCharge Charge(JsonObject p, string? eventName)
    {
        string? S(string name) => p[name] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
        var due = DateOnly.TryParse(S("dueDate"), CultureInfo.InvariantCulture, out var d) ? d : DateOnly.FromDateTime(DateTime.UtcNow);
        var paidText = S("clientPaymentDate") ?? S("paymentDate") ?? S("confirmedDate");
        DateTimeOffset? paid = DateOnly.TryParse(paidText, CultureInfo.InvariantCulture, out var pd) ? new DateTimeOffset(pd.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(-3)) : null;
        var value = p["value"] is JsonValue jv && jv.TryGetValue<decimal>(out var dec) ? dec : 0m;
        return new GatewayCharge(
            S("id") ?? string.Empty, S("subscription"), S("customer"), S("externalReference"), Status(S("status"), eventName), value, due,
            Method(S("billingType")), S("invoiceUrl"), paid, S("description"));
    }

    public static string ErrorMessage(string body, int status)
    {
        try
        {
            if (JsonNode.Parse(body)?["errors"] is JsonArray errors && errors.Count > 0)
            {
                return string.Join("; ", errors.Select(e => e?["description"]?.GetValue<string>()).Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }
        catch (JsonException)
        {
            // corpo nao e JSON: cai no generico
        }

        return status == 401 ? "chave do Asaas inválida (ASAAS_API_KEY)" : $"erro {status} no Asaas";
    }
}

/// <summary>
/// Webhook do Asaas: o token configurado no painel do Asaas chega no cabecalho asaas-access-token.
/// O gateway simulado usa o mesmo formato (os testes mandam eventos como o Asaas mandaria).
/// </summary>
internal sealed class AsaasWebhookReader(AsaasOptions options) : IBillingWebhookReader
{
    public bool Configured => !string.IsNullOrWhiteSpace(options.WebhookToken);

    public bool Authorized(string? token) =>
        Configured && token is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(options.WebhookToken!));

    public BillingEvent? Read(string body)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }

        var name = root?["event"]?.GetValue<string>();
        if (root is null || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (name.StartsWith("PAYMENT_", StringComparison.Ordinal) && root["payment"] is JsonObject payment)
        {
            var charge = AsaasMapping.Charge(payment, name);
            return string.IsNullOrEmpty(charge.Id) ? null : new BillingEvent(name, charge, charge.SubscriptionId, charge.CustomerId, charge.ExternalReference, false);
        }

        if (name.StartsWith("SUBSCRIPTION_", StringComparison.Ordinal) && root["subscription"] is JsonObject sub)
        {
            string? S(string n) => sub[n] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
            var canceled = name is "SUBSCRIPTION_DELETED" or "SUBSCRIPTION_INACTIVATED" || S("status") == "INACTIVE" || sub["deleted"] is JsonValue dv && dv.TryGetValue<bool>(out var del) && del;
            return new BillingEvent(name, null, S("id"), S("customer"), S("externalReference"), canceled);
        }

        return new BillingEvent(name, null, null, null, null, false); // evento que o Vitta nao usa: ignora
    }
}
