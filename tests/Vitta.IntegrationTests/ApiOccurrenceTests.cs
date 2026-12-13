using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Vitta.IntegrationTests;

/// <summary>Ocorrencias da carteira de ponta a ponta: marcar antes e depois de importar, e ver na importacao e no cliente.</summary>
public sealed class ApiOccurrenceTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";
    private const string Mag = "0199a000-0000-7000-8000-000000000001";

    private HttpClient Client(string? token = null)
    {
        var http = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://vitta.test") });
        if (token is not null)
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http;
    }

    private async Task<string> LoginAsync(string email)
    {
        var res = await Client().PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private async Task<HttpClient> NewTenantAsync()
    {
        var slug = "occ-" + Guid.NewGuid().ToString("N")[..8];
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Corretora " + slug, slug, adminName = "Marina", adminEmail = $"admin@{slug}.test", adminPassword = Password, plan = "Large" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return Client(await LoginAsync($"admin@{slug}.test"));
    }

    private static async Task<JsonElement> ImportAsync(HttpClient http, string month, string csv)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(Mag), "insurerId" },
            { new StringContent(month), "referenceMonth" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "carteira.csv" },
        };
        var res = await http.PostAsync("/api/portfolio/imports", form);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task ExitsExplainedBeforeAndAfterImport_ShowOnImportAndClientHistory()
    {
        var http = await NewTenantAsync();
        const string header = "Apólice;Segurado;CPF;Prêmio\n";
        await ImportAsync(http, "2026-10", header + "100;Ana;52998224725;100,00\n200;Bia;11144477735;80,00\n300;Caio;39053344705;50,00\n");

        // Antes de importar novembro: Bia avisou que vai migrar de plano (apolice 200 -> nova).
        var clients = await http.GetFromJsonAsync<JsonElement>("/api/clients?search=Bia");
        var bia = clients.GetProperty("items")[0].GetProperty("id").GetGuid();
        var policy = (await http.GetFromJsonAsync<JsonElement>($"/api/policies?clientId={bia}")).GetProperty("items")[0].GetProperty("id").GetGuid();
        var before = await http.PostAsJsonAsync("/api/portfolio/occurrences", new
        {
            clientId = bia,
            policyId = policy,
            occurrence = new { category = "PlanMigration", description = "Plano A → B", referenceMonth = "2026-11-01", expectedReturnMonth = "2026-12-01", expectedRevenue = 160m },
        });
        Assert.Equal(HttpStatusCode.Created, before.StatusCode);
        var created = await before.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Deferral", "Marina"), (created.GetProperty("impact").GetString(), created.GetProperty("markedByName").GetString()));

        var nov = await ImportAsync(http, "2026-11", header + "100;Ana;52998224725;100,00\n");
        Assert.Equal((2, 1, 1), (nov.GetProperty("left").GetInt32(), nov.GetProperty("leftExplained").GetInt32(), nov.GetProperty("leftDeferred").GetInt32()));

        // Depois de importar: explica a saida do Caio direto na importacao.
        var caio = nov.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("holderName").GetString() == "Caio");
        Assert.Equal(JsonValueKind.Null, caio.GetProperty("occurrence").ValueKind);
        var after = await http.PostAsJsonAsync("/api/portfolio/occurrences",
            new { portfolioChangeId = caio.GetProperty("id").GetGuid(), occurrence = new { category = "BrokerChange" } });
        Assert.Equal(HttpStatusCode.Created, after.StatusCode);
        var again = await http.PostAsJsonAsync("/api/portfolio/occurrences",
            new { portfolioChangeId = caio.GetProperty("id").GetGuid(), occurrence = new { category = "Death" } });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var detail = await http.GetFromJsonAsync<JsonElement>($"/api/portfolio/imports/{nov.GetProperty("id").GetGuid()}");
        Assert.Equal((2, 1), (detail.GetProperty("leftExplained").GetInt32(), detail.GetProperty("leftDeferred").GetInt32()));
        var caioNow = detail.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("holderName").GetString() == "Caio");
        Assert.Equal("BrokerChange", caioNow.GetProperty("occurrence").GetProperty("category").GetString());

        // Historico do cliente; editar muda o impacto pela categoria.
        var history = await http.GetFromJsonAsync<JsonElement>($"/api/portfolio/occurrences?clientId={bia}");
        var item = Assert.Single(history.EnumerateArray());
        Assert.Equal(("MAG Seguros (Mongeral Aegon)", "200"), (item.GetProperty("insurerName").GetString(), item.GetProperty("policyNumber").GetString()));
        var edited = await http.PutAsJsonAsync($"/api/portfolio/occurrences/{item.GetProperty("id").GetGuid()}",
            new { category = "CancelledByClient", description = "Desistiu da migração" });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var editedBody = await edited.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Loss", "Marina"), (editedBody.GetProperty("impact").GetString(), editedBody.GetProperty("updatedByName").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/portfolio/occurrences/{item.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Empty((await http.GetFromJsonAsync<JsonElement>($"/api/portfolio/occurrences?clientId={bia}")).EnumerateArray());
    }

    [Fact]
    public async Task Analysis_SavedWithSystemNumbers_EvenWithoutAiOrSmtp_OnlyForAdmins()
    {
        var http = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/portfolio/analyses", new { sendEmail = false })).StatusCode);

        const string header = "Apólice;Segurado;CPF;Prêmio\n";
        await ImportAsync(http, "2026-10", header + "100;Ana;52998224725;100,00\n200;Bia;11144477735;80,00\n");
        await ImportAsync(http, "2026-11", header + "100;Ana;52998224725;100,00\n");

        var res = await http.PostAsJsonAsync("/api/portfolio/analyses", new { sendEmail = true });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var a = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Manual", "2026-11-01"), (a.GetProperty("trigger").GetString(), a.GetProperty("referenceMonth").GetString()));
        Assert.NotEqual(JsonValueKind.Null, a.GetProperty("aiError").ValueKind); // IA fora do ar nos testes
        Assert.Contains(a.GetProperty("emailStatus").GetString(), new[] { "EmailNotConfigured", "Failed" });
        var current = a.GetProperty("metrics").GetProperty("current");
        Assert.Equal((1, 1, 100m), (current.GetProperty("policies").GetInt32(), current.GetProperty("leftUnexplained").GetInt32(), current.GetProperty("premium").GetDecimal()));

        var metrics = await http.GetFromJsonAsync<JsonElement>($"/api/portfolio/metrics?insurerId={Mag}&months=12");
        Assert.Equal((2, 1), (metrics.GetProperty("series").GetArrayLength(), metrics.GetProperty("current").GetProperty("left").GetInt32()));
        Assert.False((await http.GetFromJsonAsync<JsonElement>($"/api/portfolio/metrics?insurerId={Guid.NewGuid()}")).GetProperty("hasData").GetBoolean());

        // Envio forcado: so para outro e-mail (sem SMTP nos testes, fica registrado para quem iria).
        var id = a.GetProperty("id").GetGuid();
        var sent = await http.PostAsJsonAsync($"/api/portfolio/analyses/{id}/send", new { toAdmins = false, extraRecipients = new[] { " Irmao@Corretora.test " } });
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        var resent = await sent.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("irmao@corretora.test", Assert.Single(resent.GetProperty("recipients").EnumerateArray()).GetString());
        Assert.Contains(resent.GetProperty("emailStatus").GetString(), new[] { "EmailNotConfigured", "Failed" });
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync($"/api/portfolio/analyses/{id}/send", new { toAdmins = false, extraRecipients = new[] { "sem-arroba" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync($"/api/portfolio/analyses/{id}/send", new { toAdmins = false, extraRecipients = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await http.PostAsJsonAsync($"/api/portfolio/analyses/{Guid.NewGuid()}/send", new { toAdmins = true })).StatusCode);

        var list = await http.GetFromJsonAsync<JsonElement>("/api/portfolio/analyses");
        Assert.Equal(a.GetProperty("id").GetGuid(), Assert.Single(list.EnumerateArray()).GetProperty("id").GetGuid());
        var settings = await http.GetFromJsonAsync<JsonElement>("/api/settings/notifications");
        Assert.True(settings.GetProperty("analysisEmailEnabled").GetBoolean());

        // Assistente nao ve a analise (traz a comissao da corretora toda).
        var email = $"assist-{Guid.NewGuid():N}@x.test";
        var created = await http.PostAsJsonAsync("/api/users", new { name = "Assistente", email, role = "Assistant", temporaryPassword = Password, phone = "(11) 98765-4321" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var users = await http.GetFromJsonAsync<JsonElement>("/api/users");
        Assert.Contains(users.EnumerateArray(), u => u.GetProperty("email").GetString() == email && u.GetProperty("phone").GetString() == "11987654321");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync("/api/users", new { name = "X", email = $"x-{Guid.NewGuid():N}@x.test", role = "Assistant", temporaryPassword = Password, phone = "123" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(await LoginAsync(email)).GetAsync("/api/portfolio/analyses")).StatusCode);
    }
}
