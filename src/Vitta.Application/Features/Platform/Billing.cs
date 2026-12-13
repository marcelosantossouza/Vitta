using System.Globalization;
using System.Net;
using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Platform;

// Cobranca das assinaturas (#19). O gateway fica atras de IPaymentGateway (Asaas primeiro; Stripe depois, se precisar).
// Sem chave no .env: em desenvolvimento/testes usa o gateway simulado; em producao a cobranca fica desligada.
// Inadimplencia: aviso na tela e, depois de N dias (configuravel), so leitura. Dados nunca sao apagados.

// ---------- Gateway ----------

public enum BillingMode
{
    Disabled = 0,
    Simulated = 1,
    Sandbox = 2,
    Production = 3,
}

public sealed record GatewayCustomer(string Name, string TaxId, string? Email, string? Phone, string ExternalReference);

public sealed record GatewaySubscriptionRequest(
    string CustomerId, PaymentMethod Method, decimal Amount, DateOnly NextDueDate, BillingCycle Cycle, string Description, string ExternalReference);

public sealed record GatewayChargeRequest(string CustomerId, PaymentMethod Method, decimal Amount, DateOnly DueDate, string Description, string ExternalReference);

/// <summary>Cobranca como o gateway informa (na criacao, na consulta ou no webhook).</summary>
public sealed record GatewayCharge(
    string Id, string? SubscriptionId, string? CustomerId, string? ExternalReference, InvoiceStatus Status, decimal Amount, DateOnly DueDate,
    PaymentMethod Method, string? PayUrl, DateTimeOffset? PaidAt, string? Description);

public sealed record ServiceInvoiceRequest(
    string ChargeId, string Description, string? Notes, decimal Amount, DateOnly EffectiveDate, string? MunicipalServiceCode, decimal IssRate);

public sealed record GatewayServiceInvoice(string Id, string? Url);

/// <summary>Gateway de pagamento (Asaas, simulado...). Erros do gateway viram <see cref="PaymentGatewayException"/>.</summary>
public interface IPaymentGateway
{
    /// <summary>"asaas", "simulado"...</summary>
    string Name { get; }

    BillingMode Mode { get; }

    Task<string> CreateCustomerAsync(GatewayCustomer customer, CancellationToken ct = default);
    Task<string> CreateSubscriptionAsync(GatewaySubscriptionRequest request, CancellationToken ct = default);
    Task UpdateSubscriptionAmountAsync(string subscriptionId, decimal amount, CancellationToken ct = default);
    Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct = default);
    Task<GatewayCharge> CreateChargeAsync(GatewayChargeRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<GatewayCharge>> ListSubscriptionChargesAsync(string subscriptionId, CancellationToken ct = default);

    /// <summary>Emite a nota fiscal de servico de uma cobranca paga (nulo = gateway nao emite).</summary>
    Task<GatewayServiceInvoice?> IssueServiceInvoiceAsync(ServiceInvoiceRequest request, CancellationToken ct = default);
}

public sealed class PaymentGatewayException(string message) : Exception(message);

/// <summary>Evento do webhook ja traduzido do formato do gateway.</summary>
public sealed record BillingEvent(string Name, GatewayCharge? Charge, string? SubscriptionId, string? CustomerId, string? ExternalReference, bool SubscriptionCanceled);

/// <summary>Le o webhook do gateway: confere o token e traduz o corpo.</summary>
public interface IBillingWebhookReader
{
    bool Configured { get; }
    bool Authorized(string? token);
    BillingEvent? Read(string body);
}

/// <summary>Gateway simulado (so desenvolvimento): a equipe "paga" ou "vence" uma fatura para testar o fluxo.</summary>
public interface ISimulatedGateway
{
    GatewayCharge Simulate(GatewayCharge current, InvoiceStatus status);
}

// ---------- Repositorio ----------

public interface IBillingRepository
{
    Task<Subscription?> GetSubscriptionAsync(Guid tenantId, CancellationToken ct = default);
    Task<Subscription?> FindSubscriptionAsync(string? externalId, string? customerId, CancellationToken ct = default);
    Task<IReadOnlyList<Subscription>> ListSubscriptionsAsync(CancellationToken ct = default);
    Task<Invoice?> GetInvoiceAsync(string externalId, CancellationToken ct = default);
    Task<Invoice?> GetInvoiceByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Invoice>> ListInvoicesAsync(Guid? tenantId, CancellationToken ct = default);
    void Add(Subscription subscription);
    void Add(Invoice invoice);
}

// ---------- Regras compartilhadas ----------

public sealed class BillingSettingsProvider(IPlatformSettingsRepository settings)
{
    public async Task<BillingSettings> GetAsync(CancellationToken ct = default) => (await settings.GetAsync(ct))?.Billing ?? BillingSettings.Default;
}

/// <summary>Situacao da cobranca da corretora atual (API recusa escrita quando so leitura).</summary>
public sealed class BillingGate(ITenantContext tenant, ITenantRepository tenants, IBillingRepository billing, BillingSettingsProvider settings, TimeProvider time)
{
    public async Task<BillingState> StateAsync(CancellationToken ct = default)
    {
        if (tenant.TenantId is not { } id)
        {
            return BillingState.None;
        }

        if (await tenants.GetByIdAsync(id, ct) is { IsCanceled: true })
        {
            return BillingState.Canceled; // conta cancelada pela corretora (#20)
        }

        if (await billing.GetSubscriptionAsync(id, ct) is not { } sub)
        {
            return BillingState.None;
        }

        return sub.State(DateOnly.FromDateTime(time.GetUtcNow().Date), (await settings.GetAsync(ct)).ReadOnlyAfterDays);
    }

    public async Task<Result> EnsureWritableAsync(CancellationToken ct = default)
    {
        if (tenant.TenantId is { } id && await tenants.GetByIdAsync(id, ct) is { IsCanceled: true })
        {
            return BillingErrors.AccountCanceled;
        }

        return await StateAsync(ct) switch
        {
            BillingState.ReadOnly => BillingErrors.ReadOnly,
            BillingState.Canceled => BillingErrors.CanceledReadOnly,
            _ => Result.Success(),
        };
    }
}

public static class BillingMath
{
    public static string Money(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>Valor de cada cobranca pelo plano atual (fundador e usuarios extras incluidos).</summary>
    public static (PlanDefinition Plan, decimal Amount, PlanPrice Price) Amount(PlanCatalog catalog, Tenant tenant, int users, DateOnly today)
    {
        var tier = tenant.Plan ?? PlanTier.Medium;
        var price = catalog.Quote(tier, Math.Max(1, users), tenant.FounderPriceOn(today));
        return (catalog.Get(tier), tenant.BillingCycle == BillingCycle.Annual ? price.AnnualTotal : price.Monthly, price);
    }

    public static string Description(PlanDefinition plan, BillingCycle cycle) =>
        $"Vitta - plano {plan.Name} ({(cycle == BillingCycle.Annual ? "anual" : "mensal")})";

    public static string MethodLabel(PaymentMethod m) => m switch
    {
        PaymentMethod.Pix => "Pix",
        PaymentMethod.Boleto => "Boleto",
        PaymentMethod.CreditCard => "Cartão de crédito",
        _ => "A escolher (Pix, boleto ou cartão)",
    };
}

// ---------- DTOs ----------

public sealed record InvoiceDto(
    Guid Id, InvoiceKind Kind, string Description, decimal Amount, DateOnly DueDate, InvoiceStatus Status, PaymentMethod Method, DateTimeOffset? PaidAt,
    string? PayUrl, string? ServiceInvoiceUrl);

public sealed record SubscriptionDto(
    PaymentMethod Method, string MethodLabel, BillingCycle Cycle, decimal Amount, decimal MonthlyEquivalent, SubscriptionStatus Status, BillingState State,
    DateOnly? NextDueDate, DateOnly? OverdueSince, int DaysOverdue, int? ReadOnlyInDays, DateTimeOffset StartedAt, DateTimeOffset? CanceledAt,
    string? CancelReason, string TaxId, string Gateway);

/// <summary>Quanto a assinatura vai custar (formulario de ativacao).</summary>
public sealed record BillingQuoteDto(PlanTier Tier, string PlanName, BillingCycle Cycle, decimal Amount, decimal SetupFee, bool Founder, DateOnly FirstDueDate);

public sealed record BillingDto(
    BillingMode Mode, string Gateway, bool Enabled, SubscriptionDto? Subscription, IReadOnlyList<InvoiceDto> Invoices, BillingQuoteDto Quote,
    int ReadOnlyAfterDays);

internal static class BillingDtos
{
    public static InvoiceDto Invoice(Invoice i) =>
        new(i.Id, i.Kind, i.Description, i.Amount, i.DueDate, i.Status, i.Method, i.PaidAt, i.PayUrl, i.ServiceInvoiceUrl);

    public static SubscriptionDto Subscription(Subscription s, DateOnly today, int readOnlyAfterDays)
    {
        var state = s.State(today, readOnlyAfterDays);
        int? inDays = state == BillingState.Warning ? Math.Max(0, readOnlyAfterDays - s.DaysOverdue(today)) : null;
        return new SubscriptionDto(
            s.Method, BillingMath.MethodLabel(s.Method), s.Cycle, s.Amount, s.MonthlyEquivalent, s.Status, state, s.NextDueDate, s.OverdueSince,
            s.DaysOverdue(today), inDays, s.StartedAt, s.CanceledAt, s.CancelReason, TaxDocument.Mask(s.TaxId), s.Gateway);
    }
}

// ---------- Consulta (corretora ou superadmin) ----------

/// <summary>Assinatura e faturas. TenantId nulo = corretora atual (Meu plano).</summary>
public sealed record GetBillingQuery(Guid? TenantId) : IQuery<Result<BillingDto>>;

public sealed class GetBillingHandler(
    ITenantContext tenantContext, ITenantRepository tenants, IBillingRepository billing, IPaymentGateway gateway, PlanCatalogProvider plans,
    BillingSettingsProvider settings, IPlatformQueries queries, TimeProvider time) : IQueryHandler<GetBillingQuery, Result<BillingDto>>
{
    public async ValueTask<Result<BillingDto>> Handle(GetBillingQuery q, CancellationToken ct)
    {
        var id = q.TenantId ?? tenantContext.TenantId;
        if (id is null || await tenants.GetByIdAsync(id.Value, ct) is not { } tenant)
        {
            return Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
        }

        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.Date);
        var rules = await settings.GetAsync(ct);
        var catalog = await plans.GetAsync(ct);
        var users = (await queries.PlanCountsAsync(tenant.Id, ct)).GetValueOrDefault(tenant.Id)?.Users ?? 1;
        var (plan, amount, price) = BillingMath.Amount(catalog, tenant, users, today);
        var sub = await billing.GetSubscriptionAsync(tenant.Id, ct);
        var invoices = await billing.ListInvoicesAsync(tenant.Id, ct);
        var firstDue = StartSubscriptionHandler.FirstDueDate(tenant, now, null);
        var quote = new BillingQuoteDto(plan.Tier, plan.Name, tenant.BillingCycle, amount, sub?.SetupCharged == true ? 0 : plan.SetupFee, price.Founder, firstDue);
        return new BillingDto(
            gateway.Mode, gateway.Name, gateway.Mode != BillingMode.Disabled, sub is null ? null : BillingDtos.Subscription(sub, today, rules.ReadOnlyAfterDays),
            invoices.Select(BillingDtos.Invoice).ToList(), quote, rules.ReadOnlyAfterDays);
    }
}

// ---------- Ativar assinatura ----------

/// <summary>Ativa (ou reativa) a assinatura. TenantId nulo = a propria corretora (admin, em Meu plano).</summary>
public sealed record StartSubscriptionCommand(Guid? TenantId, PaymentMethod Method, string TaxId, decimal? SetupFee = null, DateOnly? FirstDueDate = null)
    : ICommand<Result<BillingDto>>;

public sealed class StartSubscriptionHandler(
    ITenantContext tenantContext, ITenantRepository tenants, IBillingRepository billing, IPaymentGateway gateway, PlanCatalogProvider plans,
    IPlatformQueries queries, AuditLog audit, TimeProvider time, IUnitOfWork uow, ISender sender, ILogger<StartSubscriptionHandler> logger)
    : ICommandHandler<StartSubscriptionCommand, Result<BillingDto>>
{
    /// <summary>Primeiro vencimento: fim do teste gratis (se ainda vale) ou daqui a 3 dias.</summary>
    public static DateOnly FirstDueDate(Tenant tenant, DateTimeOffset now, DateOnly? requested)
    {
        var today = DateOnly.FromDateTime(now.Date);
        if (requested is { } r && r >= today)
        {
            return r;
        }

        return tenant.InTrial(now) && tenant.TrialEndsAt is { } end ? DateOnly.FromDateTime(end.Date) : today.AddDays(3);
    }

    public async ValueTask<Result<BillingDto>> Handle(StartSubscriptionCommand c, CancellationToken ct)
    {
        if (gateway.Mode == BillingMode.Disabled)
        {
            return BillingErrors.NotConfigured;
        }

        var id = c.TenantId ?? tenantContext.TenantId;
        if (id is null || await tenants.GetByIdAsync(id.Value, ct) is not { } tenant)
        {
            return Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
        }

        if (TaxDocument.Normalize(c.TaxId) is not { } taxId)
        {
            return BillingErrors.InvalidDocument;
        }

        if (c.SetupFee is < 0)
        {
            return Error.Validation("Billing.SetupFee", "Implantação não pode ser negativa.");
        }

        var sub = await billing.GetSubscriptionAsync(tenant.Id, ct);
        if (sub is { Status: not SubscriptionStatus.Canceled })
        {
            return BillingErrors.AlreadyActive;
        }

        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.Date);
        var catalog = await plans.GetAsync(ct);
        var users = (await queries.PlanCountsAsync(tenant.Id, ct)).GetValueOrDefault(tenant.Id)?.Users ?? 1;
        var (plan, amount, _) = BillingMath.Amount(catalog, tenant, users, today);
        var firstDue = FirstDueDate(tenant, now, c.FirstDueDate);
        var reference = tenant.Id.ToString();

        try
        {
            if (sub is null || sub.TaxId != taxId || sub.Gateway != gateway.Name)
            {
                var admin = (await queries.AdminContactsAsync(ct)).Where(a => a.TenantId == tenant.Id).OrderByDescending(a => a.IsPrimary).FirstOrDefault();
                var customerId = await gateway.CreateCustomerAsync(new GatewayCustomer(tenant.Name, taxId, admin?.Email, admin?.Phone, reference), ct);
                if (sub is null)
                {
                    sub = Subscription.Create(tenant.Id, gateway.Name, customerId, taxId, now);
                    billing.Add(sub);
                }
                else
                {
                    sub.UseCustomer(customerId, taxId);
                }
            }

            var externalId = await gateway.CreateSubscriptionAsync(
                new GatewaySubscriptionRequest(sub.CustomerId, c.Method, amount, firstDue, tenant.BillingCycle, BillingMath.Description(plan, tenant.BillingCycle), reference),
                ct);
            sub.Start(externalId, c.Method, tenant.BillingCycle, amount, firstDue, now);

            var setup = c.SetupFee ?? plan.SetupFee;
            if (setup > 0 && !sub.SetupCharged)
            {
                var charge = await gateway.CreateChargeAsync(
                    new GatewayChargeRequest(sub.CustomerId, c.Method, setup, today.AddDays(3), $"Vitta - implantação (plano {plan.Name})", reference), ct);
                Upsert(tenant.Id, charge, InvoiceKind.Setup);
                sub.MarkSetupCharged();
            }

            foreach (var charge in await gateway.ListSubscriptionChargesAsync(externalId, ct))
            {
                Upsert(tenant.Id, charge, InvoiceKind.Subscription);
            }
        }
        catch (PaymentGatewayException ex)
        {
            logger.LogWarning("Gateway recusou a assinatura da corretora {Tenant}: {Message}", tenant.Id, ex.Message);
            return BillingErrors.Gateway(ex.Message);
        }

        audit.Write("billing.start", tenant.Id,
            $"{plan.Name} {(tenant.BillingCycle == BillingCycle.Annual ? "anual" : "mensal")} {BillingMath.Money(amount)}; {BillingMath.MethodLabel(c.Method)}; 1º vencimento {firstDue:dd/MM/yyyy}");
        await uow.SaveChangesAsync(ct);
        return await sender.Send(new GetBillingQuery(tenant.Id), ct);
    }

    private void Upsert(Guid tenantId, GatewayCharge charge, InvoiceKind kind)
    {
        var invoice = Invoice.Create(tenantId, charge.Id, charge.SubscriptionId, kind, charge.Description ?? (kind == InvoiceKind.Setup ? "Implantação" : "Mensalidade"));
        invoice.Apply(charge.Status, charge.Amount, charge.DueDate, charge.Method, charge.PayUrl, charge.PaidAt);
        billing.Add(invoice);
    }
}

// ---------- Cancelar ----------

/// <summary>Cancela a assinatura no gateway. Os dados ficam (so leitura). TenantId nulo = a propria corretora.</summary>
public sealed record CancelSubscriptionCommand(Guid? TenantId, string? Reason) : ICommand<Result>;

public sealed class CancelSubscriptionHandler(
    ITenantContext tenantContext, IBillingRepository billing, IPaymentGateway gateway, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<CancelSubscriptionCommand, Result>
{
    public async ValueTask<Result> Handle(CancelSubscriptionCommand c, CancellationToken ct)
    {
        var id = c.TenantId ?? tenantContext.TenantId;
        if (id is null || await billing.GetSubscriptionAsync(id.Value, ct) is not { } sub || sub.Status == SubscriptionStatus.Canceled)
        {
            return BillingErrors.NoSubscription;
        }

        try
        {
            if (sub.ExternalId is { } ext && sub.Gateway == gateway.Name)
            {
                await gateway.CancelSubscriptionAsync(ext, ct);
            }
        }
        catch (PaymentGatewayException ex)
        {
            return BillingErrors.Gateway(ex.Message);
        }

        sub.Cancel(c.Reason, time.GetUtcNow());
        foreach (var pending in (await billing.ListInvoicesAsync(id, ct)).Where(i => i.Status == InvoiceStatus.Pending && i.Kind == InvoiceKind.Subscription))
        {
            var tracked = await billing.GetInvoiceByIdAsync(pending.Id, ct);
            tracked?.Apply(InvoiceStatus.Canceled, tracked.Amount, tracked.DueDate, tracked.Method, null, null);
        }

        audit.Write("billing.cancel", id, string.IsNullOrWhiteSpace(c.Reason) ? null : c.Reason.Trim());
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Webhook ----------

public sealed record HandleBillingEventCommand(BillingEvent Event) : ICommand<Result>;

public sealed class HandleBillingEventHandler(
    IBillingRepository billing, ITenantRepository tenants, IPaymentGateway gateway, BillingSettingsProvider settings, IPlatformQueries queries,
    IEmailSender email, AuditLog audit, TimeProvider time, IUnitOfWork uow, ILogger<HandleBillingEventHandler> logger)
    : ICommandHandler<HandleBillingEventCommand, Result>
{
    public async ValueTask<Result> Handle(HandleBillingEventCommand c, CancellationToken ct)
    {
        var e = c.Event;
        var sub = await FindAsync(e, ct);
        if (sub is null)
        {
            // Cobranca de fora do Vitta (ou de outro ambiente): ignora sem erro, para o gateway nao reenviar sem fim.
            logger.LogInformation("Webhook {Event} sem assinatura conhecida (cobrança {Charge})", e.Name, e.Charge?.Id);
            return Result.Success();
        }

        var now = time.GetUtcNow();
        if (e.SubscriptionCanceled)
        {
            if (sub.Status != SubscriptionStatus.Canceled)
            {
                sub.Cancel("cancelada no gateway", now);
                audit.Write("billing.cancel", sub.TenantId, "cancelada no gateway");
            }

            await uow.SaveChangesAsync(ct);
            return Result.Success();
        }

        if (e.Charge is not { } charge)
        {
            return Result.Success();
        }

        var invoice = await billing.GetInvoiceAsync(charge.Id, ct);
        var isNew = invoice is null;
        if (invoice is null)
        {
            var kind = charge.SubscriptionId is not null ? InvoiceKind.Subscription : InvoiceKind.Setup;
            invoice = Invoice.Create(sub.TenantId, charge.Id, charge.SubscriptionId, kind, charge.Description ?? (kind == InvoiceKind.Setup ? "Implantação" : "Mensalidade"));
            billing.Add(invoice);
        }

        var changed = invoice.Apply(charge.Status, charge.Amount, charge.DueDate, charge.Method, charge.PayUrl, charge.PaidAt) || isNew;
        var tenant = await tenants.GetByIdAsync(sub.TenantId, ct);
        var wasOverdue = sub.Status == SubscriptionStatus.Overdue;

        // Situacao da assinatura = fatura vencida mais antiga (a do evento ja com o novo status).
        var all = (await billing.ListInvoicesAsync(sub.TenantId, ct)).Where(i => i.Id != invoice.Id).Append(invoice);
        var oldest = all.Where(i => i.Status == InvoiceStatus.Overdue).Select(i => (DateOnly?)i.DueDate).Min();
        sub.Reconcile(oldest);
        if (invoice.Kind == InvoiceKind.Subscription && charge.Status is InvoiceStatus.Pending && charge.DueDate > (sub.NextDueDate ?? DateOnly.MinValue))
        {
            sub.SetNextDueDate(charge.DueDate);
        }

        if (changed)
        {
            switch (charge.Status)
            {
                case InvoiceStatus.Paid:
                    audit.Write("billing.paid", sub.TenantId, $"{invoice.Description} {BillingMath.Money(charge.Amount)}");
                    if (tenant is { Status: TenantStatus.Trial })
                    {
                        tenant.SetStatus(TenantStatus.Active); // pagou: sai do teste gratis
                    }

                    await IssueServiceInvoiceAsync(invoice, ct);
                    break;
                case InvoiceStatus.Overdue:
                    audit.Write("billing.overdue", sub.TenantId, $"{invoice.Description} {BillingMath.Money(charge.Amount)}, venceu {charge.DueDate:dd/MM/yyyy}");
                    if (!wasOverdue && tenant is not null)
                    {
                        await WarnOverdueAsync(tenant, invoice, ct);
                    }

                    break;
                case InvoiceStatus.Refunded or InvoiceStatus.Canceled:
                    audit.Write("billing.invoice", sub.TenantId, $"{invoice.Description}: {(charge.Status == InvoiceStatus.Refunded ? "estornada" : "cancelada")}");
                    break;
            }
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<Subscription?> FindAsync(BillingEvent e, CancellationToken ct)
    {
        var reference = e.ExternalReference ?? e.Charge?.ExternalReference;
        if (Guid.TryParse(reference, out var tenantId) && await billing.GetSubscriptionAsync(tenantId, ct) is { } byTenant)
        {
            return byTenant;
        }

        return await billing.FindSubscriptionAsync(e.SubscriptionId ?? e.Charge?.SubscriptionId, e.CustomerId ?? e.Charge?.CustomerId, ct);
    }

    private async Task IssueServiceInvoiceAsync(Invoice invoice, CancellationToken ct)
    {
        var rules = await settings.GetAsync(ct);
        if (!rules.ServiceInvoiceEnabled || invoice.ServiceInvoiceId is not null)
        {
            return;
        }

        try
        {
            var nf = await gateway.IssueServiceInvoiceAsync(
                new ServiceInvoiceRequest(invoice.ExternalId, rules.ServiceDescription ?? invoice.Description, rules.ServiceInvoiceNotes, invoice.Amount,
                    DateOnly.FromDateTime(time.GetUtcNow().Date), rules.MunicipalServiceCode, rules.IssRate), ct);
            if (nf is not null)
            {
                invoice.SetServiceInvoice(nf.Id, nf.Url);
                audit.Write("billing.nf", invoice.TenantId, invoice.Description);
            }
        }
        catch (PaymentGatewayException ex)
        {
            // Pagamento vale mesmo sem a nota: fica registrado para a equipe emitir pelo painel do gateway.
            logger.LogWarning("Nota fiscal nao emitida para {Invoice}: {Message}", invoice.ExternalId, ex.Message);
            audit.Write("billing.nf_error", invoice.TenantId, ex.Message);
        }
    }

    private async Task WarnOverdueAsync(Tenant tenant, Invoice invoice, CancellationToken ct)
    {
        if (!email.IsConfigured)
        {
            return;
        }

        var admins = (await queries.AdminContactsAsync(ct)).Where(a => a.TenantId == tenant.Id).Select(a => a.Email).Distinct().ToList();
        if (admins.Count == 0)
        {
            return;
        }

        var days = (await settings.GetAsync(ct)).ReadOnlyAfterDays;
        var url = $"{(email.AppUrl ?? string.Empty).TrimEnd('/')}/meu-plano";
        var name = WebUtility.HtmlEncode(tenant.Name);
        var text = $"A fatura \"{invoice.Description}\" de {BillingMath.Money(invoice.Amount)} venceu em {invoice.DueDate:dd/MM/yyyy}. "
            + $"Se não for paga em {days} dias, o Vitta fica só leitura (nenhum dado é apagado). Pague em: {url}";
        var html = $"<p>Olá, {name}!</p><p>A fatura <strong>{WebUtility.HtmlEncode(invoice.Description)}</strong> de {BillingMath.Money(invoice.Amount)} "
            + $"venceu em {invoice.DueDate:dd/MM/yyyy}.</p><p>Se não for paga em {days} dias, o Vitta fica só leitura (nenhum dado é apagado).</p>"
            + $"<p><a href=\"{url}\">Ver a fatura e pagar</a></p><p>Equipe Vitta</p>";
        try
        {
            // Um e-mail por destinatario (ninguem ve o endereco dos outros).
            foreach (var to in admins)
            {
                await email.SendAsync(new EmailMessage([to], "Vitta: pagamento em atraso", html, text), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Aviso de atraso nao enviado para a corretora {Tenant}", tenant.Id);
        }
    }
}

/// <summary>So no gateway simulado: a equipe marca uma fatura como paga/vencida para testar (vira um evento de webhook).</summary>
public sealed record SimulateInvoiceCommand(Guid InvoiceId, InvoiceStatus Status) : ICommand<Result>;

public sealed class SimulateInvoiceHandler(IBillingRepository billing, IPaymentGateway gateway, ISender sender) : ICommandHandler<SimulateInvoiceCommand, Result>
{
    public async ValueTask<Result> Handle(SimulateInvoiceCommand c, CancellationToken ct)
    {
        if (gateway is not ISimulatedGateway sim)
        {
            return Error.Forbidden("Billing.NotSimulated", "Só dá para simular no modo simulado.");
        }

        if (await billing.GetInvoiceByIdAsync(c.InvoiceId, ct) is not { } invoice || await billing.GetSubscriptionAsync(invoice.TenantId, ct) is not { } sub)
        {
            return Error.NotFound("Billing.Invoice", "Fatura não encontrada.");
        }

        var current = new GatewayCharge(invoice.ExternalId, invoice.SubscriptionExternalId, sub.CustomerId, invoice.TenantId.ToString(), invoice.Status,
            invoice.Amount, invoice.DueDate, invoice.Method, invoice.PayUrl, invoice.PaidAt, invoice.Description);
        var charge = sim.Simulate(current, c.Status);

        return await sender.Send(new HandleBillingEventCommand(new BillingEvent("SIMULATED", charge, charge.SubscriptionId, charge.CustomerId, charge.ExternalReference, false)), ct);
    }
}

// ---------- Rotina diaria: valor da assinatura acompanha o plano ----------

/// <summary>
/// Ajusta o valor das assinaturas quando o plano, os usuarios extras ou o preco de fundador mudam (ex.: fim dos 12 meses).
/// Devolve quantas mudaram.
/// </summary>
public sealed record SyncSubscriptionsCommand : ICommand<int>;

public sealed class SyncSubscriptionsHandler(
    IBillingRepository billing, ITenantRepository tenants, IPaymentGateway gateway, PlanCatalogProvider plans, IPlatformQueries queries, AuditLog audit,
    TimeProvider time, IUnitOfWork uow, ILogger<SyncSubscriptionsHandler> logger) : ICommandHandler<SyncSubscriptionsCommand, int>
{
    public async ValueTask<int> Handle(SyncSubscriptionsCommand c, CancellationToken ct)
    {
        if (gateway.Mode == BillingMode.Disabled)
        {
            return 0;
        }

        var today = DateOnly.FromDateTime(time.GetUtcNow().Date);
        var catalog = await plans.GetAsync(ct);
        var counts = await queries.PlanCountsAsync(null, ct);
        var changed = 0;
        foreach (var listed in (await billing.ListSubscriptionsAsync(ct)).Where(s => s.Status != SubscriptionStatus.Canceled && s.Gateway == gateway.Name))
        {
            if (await tenants.GetByIdAsync(listed.TenantId, ct) is not { } tenant || tenant.BillingCycle != listed.Cycle)
            {
                continue; // troca de ciclo exige nova assinatura (a equipe cancela e ativa de novo)
            }

            var (_, amount, _) = BillingMath.Amount(catalog, tenant, counts.GetValueOrDefault(tenant.Id)?.Users ?? 1, today);
            if (amount == listed.Amount || listed.ExternalId is not { } ext)
            {
                continue;
            }

            try
            {
                await gateway.UpdateSubscriptionAmountAsync(ext, amount, ct);
                var sub = await billing.GetSubscriptionAsync(tenant.Id, ct);
                sub!.ChangeAmount(amount);
                audit.Write("billing.amount", tenant.Id, $"{BillingMath.Money(listed.Amount)} -> {BillingMath.Money(amount)}");
                changed++;
            }
            catch (PaymentGatewayException ex)
            {
                logger.LogWarning("Valor da assinatura da corretora {Tenant} nao atualizado: {Message}", tenant.Id, ex.Message);
            }
        }

        await uow.SaveChangesAsync(ct);
        return changed;
    }
}

// ---------- Financeiro (area da Vitta) ----------

public sealed record FinanceMonthDto(DateOnly Month, decimal Received);

public sealed record FinanceTenantDto(
    Guid TenantId, string TenantName, SubscriptionStatus Status, BillingState State, decimal Amount, BillingCycle Cycle, int DaysOverdue, decimal OverdueAmount,
    DateOnly? NextDueDate, DateTimeOffset? CanceledAt, string? CancelReason, string? AdminPhone);

public sealed record FinanceInvoiceDto(Guid Id, Guid TenantId, string TenantName, string Description, decimal Amount, DateOnly DueDate, InvoiceStatus Status, DateTimeOffset? PaidAt);

public sealed record FinanceDto(
    BillingMode Mode, string Gateway, bool WebhookConfigured, string? WebhookUrl, decimal Mrr, int ActiveSubscriptions, decimal ReceivedThisMonth,
    decimal OpenAmount, decimal OverdueAmount, IReadOnlyList<FinanceTenantDto> Delinquent, IReadOnlyList<FinanceTenantDto> Canceled,
    IReadOnlyList<FinanceTenantDto> Subscriptions, IReadOnlyList<FinanceMonthDto> Months, IReadOnlyList<FinanceInvoiceDto> RecentInvoices, BillingSettings Settings);

public sealed record GetFinanceQuery : IQuery<FinanceDto>;

public sealed class GetFinanceHandler(
    IBillingRepository billing, ITenantRepository tenants, IPaymentGateway gateway, IBillingWebhookReader webhook, BillingSettingsProvider settings,
    IPlatformQueries queries, IEmailSender email, TimeProvider time) : IQueryHandler<GetFinanceQuery, FinanceDto>
{
    public async ValueTask<FinanceDto> Handle(GetFinanceQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.Date);
        var rules = await settings.GetAsync(ct);
        var names = (await tenants.ListAsync(ct)).ToDictionary(t => t.Id, t => t.Name);
        var phones = (await queries.AdminContactsAsync(ct)).Where(a => a.Phone is not null)
            .GroupBy(a => a.TenantId).ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.IsPrimary).First().Phone);
        var subs = await billing.ListSubscriptionsAsync(ct);
        var invoices = await billing.ListInvoicesAsync(null, ct);
        string Name(Guid id) => names.GetValueOrDefault(id, "(corretora removida)");

        FinanceTenantDto Row(Subscription s) => new(
            s.TenantId, Name(s.TenantId), s.Status, s.State(today, rules.ReadOnlyAfterDays), s.Amount, s.Cycle, s.DaysOverdue(today),
            invoices.Where(i => i.TenantId == s.TenantId && i.Status == InvoiceStatus.Overdue).Sum(i => i.Amount), s.NextDueDate, s.CanceledAt, s.CancelReason,
            phones.GetValueOrDefault(s.TenantId));

        var live = subs.Where(s => s.Status != SubscriptionStatus.Canceled).ToList();
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var months = Enumerable.Range(0, 6).Select(i => monthStart.AddMonths(i - 5))
            .Select(m => new FinanceMonthDto(m, invoices.Where(i => i.Status == InvoiceStatus.Paid && i.PaidAt is { } p && p.Year == m.Year && p.Month == m.Month).Sum(i => i.Amount)))
            .ToList();
        var webhookUrl = string.IsNullOrWhiteSpace(email.AppUrl) ? null : $"{email.AppUrl!.TrimEnd('/')}/api/billing/webhook";

        return new FinanceDto(
            gateway.Mode, gateway.Name, webhook.Configured, webhookUrl, live.Sum(s => s.MonthlyEquivalent), live.Count, months[^1].Received,
            invoices.Where(i => i.Status == InvoiceStatus.Pending).Sum(i => i.Amount), invoices.Where(i => i.Status == InvoiceStatus.Overdue).Sum(i => i.Amount),
            live.Where(s => s.Status == SubscriptionStatus.Overdue).Select(Row).OrderByDescending(r => r.DaysOverdue).ToList(),
            subs.Where(s => s.Status == SubscriptionStatus.Canceled && s.CanceledAt > now.AddDays(-90)).Select(Row).OrderByDescending(r => r.CanceledAt).ToList(),
            live.Select(Row).OrderBy(r => r.TenantName, StringComparer.CurrentCulture).ToList(),
            months,
            invoices.OrderByDescending(i => i.UpdatedAt ?? i.CreatedAt).Take(20)
                .Select(i => new FinanceInvoiceDto(i.Id, i.TenantId, Name(i.TenantId), i.Description, i.Amount, i.DueDate, i.Status, i.PaidAt)).ToList(),
            rules);
    }
}

public sealed record SaveBillingSettingsCommand(BillingSettings Settings) : ICommand<Result>;

public sealed class SaveBillingSettingsHandler(IPlatformSettingsRepository settings, AuditLog audit, IUnitOfWork uow) : ICommandHandler<SaveBillingSettingsCommand, Result>
{
    public async ValueTask<Result> Handle(SaveBillingSettingsCommand c, CancellationToken ct)
    {
        var current = await settings.GetAsync(ct);
        var s = current ?? PlatformSettings.CreateDefault();
        if (s.SetBilling(c.Settings) is { IsFailure: true } invalid)
        {
            return invalid;
        }

        if (current is null)
        {
            settings.Add(s);
        }

        audit.Write("billing.settings", null,
            $"só leitura após {s.Billing.ReadOnlyAfterDays} dias; nota fiscal {(s.Billing.ServiceInvoiceEnabled ? "ligada" : "desligada")}");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
