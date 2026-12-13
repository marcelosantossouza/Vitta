using System.Net;
using System.Text;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Platform;
using Vitta.Infrastructure.Billing;

namespace Vitta.Infrastructure.UnitTests;

public sealed class AsaasTests
{
    private static readonly AsaasWebhookReader Reader = new(new AsaasOptions { WebhookToken = "segredo" });

    [Fact]
    public void Webhook_Token_IsCheckedExactly()
    {
        Assert.True(Reader.Authorized("segredo"));
        Assert.False(Reader.Authorized("segredo "));
        Assert.False(Reader.Authorized(null));
        Assert.False(new AsaasWebhookReader(new AsaasOptions()).Authorized("qualquer"));
    }

    [Theory]
    [InlineData("PAYMENT_RECEIVED", "RECEIVED", InvoiceStatus.Paid)]
    [InlineData("PAYMENT_CONFIRMED", "CONFIRMED", InvoiceStatus.Paid)]
    [InlineData("PAYMENT_OVERDUE", "OVERDUE", InvoiceStatus.Overdue)]
    [InlineData("PAYMENT_REFUNDED", "REFUNDED", InvoiceStatus.Refunded)]
    [InlineData("PAYMENT_DELETED", "PENDING", InvoiceStatus.Canceled)]
    [InlineData("PAYMENT_CREATED", "PENDING", InvoiceStatus.Pending)]
    public void Webhook_Payment_IsTranslated(string evt, string status, InvoiceStatus expected)
    {
        var body = $$$"""
            {"event":"{{{evt}}}","payment":{"id":"pay_1","customer":"cus_1","subscription":"sub_1","value":197.5,"billingType":"BOLETO",
             "status":"{{{status}}}","dueDate":"2026-12-20","paymentDate":"2026-12-19","invoiceUrl":"https://www.asaas.com/i/pay_1","externalReference":"ref"}}
            """;
        var e = Reader.Read(body)!;
        Assert.Equal(expected, e.Charge!.Status);
        Assert.Equal(197.5m, e.Charge.Amount);
        Assert.Equal(new DateOnly(2026, 12, 20), e.Charge.DueDate);
        Assert.Equal(PaymentMethod.Boleto, e.Charge.Method);
        Assert.Equal("sub_1", e.SubscriptionId);
        Assert.Equal("ref", e.ExternalReference);
        Assert.False(e.SubscriptionCanceled);
    }

    [Fact]
    public void Webhook_SubscriptionDeleted_Cancels_AndGarbageIsNull()
    {
        var e = Reader.Read("""{"event":"SUBSCRIPTION_DELETED","subscription":{"id":"sub_9","customer":"cus_9","externalReference":"t"}}""")!;
        Assert.True(e.SubscriptionCanceled);
        Assert.Equal("sub_9", e.SubscriptionId);
        Assert.Null(Reader.Read("nada"));
        Assert.Null(Reader.Read("""{"payment":{}}"""));
    }

    [Fact]
    public async Task Gateway_SendsKey_AndTranslatesErrors()
    {
        HttpRequestMessage? seen = null;
        var handler = new StubHandler(req =>
        {
            seen = req;
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"errors":[{"code":"invalid_cpfCnpj","description":"O CPF/CNPJ informado é inválido."}]}""", Encoding.UTF8, "application/json"),
            };
        });
        var options = new AsaasOptions { ApiKey = "k" };
        var http = new HttpClient(handler) { BaseAddress = new Uri(options.EffectiveBaseUrl) };
        http.DefaultRequestHeaders.Add("access_token", "k");
        var gateway = new AsaasPaymentGateway(http, options);

        var ex = await Assert.ThrowsAsync<PaymentGatewayException>(() => gateway.CreateCustomerAsync(new GatewayCustomer("X", "1", null, null, "r")));
        Assert.Equal("O CPF/CNPJ informado é inválido.", ex.Message);
        Assert.Equal("https://api-sandbox.asaas.com/v3/customers", seen!.RequestUri!.ToString());
        Assert.Equal("k", seen.Headers.GetValues("access_token").Single());
        Assert.Equal(BillingMode.Sandbox, gateway.Mode);
        Assert.Equal("https://api.asaas.com/v3/", new AsaasOptions { Environment = "production" }.EffectiveBaseUrl);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
