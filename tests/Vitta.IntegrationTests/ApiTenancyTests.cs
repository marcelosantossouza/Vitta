using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Vitta.IntegrationTests;

/// <summary>API de ponta a ponta (SQLite temporario): duas corretoras nao enxergam os dados uma da outra.</summary>
public sealed class ApiTenancyTests : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";

    public sealed class Api : WebApplicationFactory<Program>
    {
        private readonly TestDatabase _db = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:Provider", "Sqlite");
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("ConnectionStrings:Vitta", _db.ConnectionString);
            builder.UseSetting("Auth:Jwt:Key", "chave-de-teste-com-pelo-menos-32-caracteres!!");
            builder.UseSetting("Billing:Simulated", "true");
            builder.UseSetting("Billing:Asaas:WebhookToken", "token-do-webhook-de-teste");
            builder.UseSetting("Auth:SeedAdmin:Email", "admin@corretora.test");
            builder.UseSetting("Auth:SeedAdmin:Password", Password);
            builder.UseSetting("Auth:SuperAdmin:Email", "equipe@vitta.test");
            builder.UseSetting("Auth:SuperAdmin:Password", Password);
            builder.UseSetting("Tenancy:BaseDomain", "vitta.test");
            builder.UseSetting("Tenancy:DefaultSlug", "corretora");
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            _db.Dispose();
        }
    }

    private readonly Api _api;

    public ApiTenancyTests(Api api) => _api = api;

    private HttpClient Client(string? token = null, string host = "vitta.test")
    {
        var http = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{host}") });
        if (token is not null)
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http;
    }

    private async Task<string> LoginAsync(string email, string password = Password)
    {
        var res = await Client().PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    /// <summary>Corretora nova + admin (slug unico por teste, a API e compartilhada entre os testes).</summary>
    private async Task<(Guid Id, string Slug, string Token)> NewTenantAsync()
    {
        var slug = "corretora-" + Guid.NewGuid().ToString("N")[..8];
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Corretora " + slug, slug, adminName = "Admin", adminEmail = $"admin@{slug}.test", adminPassword = Password, plan = "Large" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return (id, slug, await LoginAsync($"admin@{slug}.test"));
    }

    [Fact]
    public async Task ClientsOfOneTenant_AreInvisibleAndUntouchableForAnother()
    {
        var a = await NewTenantAsync();
        var b = await NewTenantAsync();
        var created = await Client(a.Token).PostAsJsonAsync("/api/clients", new { fullName = "Ana", cpf = "529.982.247-25" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var clientId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var asB = Client(b.Token);
        var list = await asB.GetFromJsonAsync<JsonElement>("/api/clients");
        Assert.Equal(0, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await asB.GetAsync($"/api/clients/{clientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await asB.PutAsJsonAsync($"/api/clients/{clientId}", new { fullName = "Hack" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await asB.DeleteAsync($"/api/clients/{clientId}")).StatusCode);

        // Mesmo CPF na corretora B e permitido.
        Assert.Equal(HttpStatusCode.Created, (await asB.PostAsJsonAsync("/api/clients", new { fullName = "Ana", cpf = "529.982.247-25" })).StatusCode);
        Assert.Equal(1, (await Client(a.Token).GetFromJsonAsync<JsonElement>("/api/clients")).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task HomeTitle_FallsBackToLeadPage_AndIsPerTenant()
    {
        var a = await NewTenantAsync();
        var b = await NewTenantAsync();
        var http = Client(a.Token);
        await http.PutAsJsonAsync("/api/settings/lead-page", new { enabled = true, brokerName = "Corretora A", headline = "Título da captação" });
        Assert.Equal("Título da captação", (await http.GetFromJsonAsync<JsonElement>("/api/settings/site")).GetProperty("headline").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/settings/site",
            new { enabled = true, homeTitle = "Título da home", homeSubtitle = "Subtítulo da home" })).StatusCode);
        var site = await Client(host: $"{a.Slug}.vitta.test").GetFromJsonAsync<JsonElement>("/api/public/site");
        Assert.Equal("Título da home", site.GetProperty("headline").GetString());
        Assert.Equal("Subtítulo da home", site.GetProperty("homeSubtitle").GetString());
        Assert.Equal("Título da captação", (await http.GetFromJsonAsync<JsonElement>("/api/settings/lead-page")).GetProperty("headline").GetString());

        Assert.Equal(JsonValueKind.Null, (await Client(b.Token).GetFromJsonAsync<JsonElement>("/api/settings/site")).GetProperty("homeSubtitle").ValueKind);
    }

    [Fact]
    public async Task UsersAndSettings_ArePerTenant()
    {
        var a = await NewTenantAsync();
        var b = await NewTenantAsync();

        var usersOfB = await Client(b.Token).GetFromJsonAsync<JsonElement>("/api/users");
        Assert.Single(usersOfB.EnumerateArray());

        var save = await Client(a.Token).PutAsJsonAsync("/api/settings/lead-page", new { enabled = true, brokerName = "Corretora A", headline = "Seguro A" });
        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);
        var pageOfB = await Client(b.Token).GetFromJsonAsync<JsonElement>("/api/settings/lead-page");
        Assert.False(pageOfB.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Roles_SuperAdminOnlyOnPlatform_TenantUsersNotOnPlatform()
    {
        var a = await NewTenantAsync();
        var super = await LoginAsync("equipe@vitta.test");

        Assert.Equal(HttpStatusCode.Forbidden, (await Client(a.Token).GetAsync("/api/platform/tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(a.Token).PostAsJsonAsync("/api/insurers", new { code = "X1", name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(super).GetAsync("/api/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client(super).GetAsync("/api/platform/tenants")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client(a.Token).GetAsync("/api/insurers")).StatusCode);
    }

    [Fact]
    public async Task DeactivatedTenant_LosesAccessImmediately()
    {
        var a = await NewTenantAsync();
        var super = Client(await LoginAsync("equipe@vitta.test"));

        Assert.Equal(HttpStatusCode.NoContent, (await super.PostAsync($"/api/platform/tenants/{a.Id}/deactivate", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(a.Token).GetAsync("/api/clients")).StatusCode);
        var login = await Client().PostAsJsonAsync("/api/auth/login", new { email = $"admin@{a.Slug}.test", password = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client(host: $"{a.Slug}.vitta.test").GetAsync("/api/public/site")).StatusCode);
    }

    [Fact]
    public async Task PublicPages_ResolveTenantByHost()
    {
        var a = await NewTenantAsync();
        var b = await NewTenantAsync();
        foreach (var t in new[] { a, b })
        {
            await Client(t.Token).PutAsJsonAsync("/api/settings/lead-page", new { enabled = true, brokerName = t.Slug, headline = "Seguro" });
        }

        // Subdominio de cada corretora
        var siteB = await Client(host: $"{b.Slug}.vitta.test").GetFromJsonAsync<JsonElement>("/api/public/site");
        Assert.Equal(b.Slug, siteB.GetProperty("brokerName").GetString());
        Assert.True(siteB.GetProperty("matchedByHost").GetBoolean());

        var lead = new { name = "Carla", phone = "21999990000", consent = true };
        Assert.Equal(HttpStatusCode.NoContent, (await Client(host: $"{b.Slug}.vitta.test").PostAsJsonAsync("/api/public/leads", lead)).StatusCode);
        Assert.Equal(1, (await Client(b.Token).GetFromJsonAsync<JsonElement>("/api/prospects")).GetArrayLength());
        Assert.Equal(0, (await Client(a.Token).GetFromJsonAsync<JsonElement>("/api/prospects")).GetArrayLength());

        // Dominio principal: corretora padrao, sem "match" (a raiz continua sendo o sistema)
        var main = await Client(host: "vitta.test").GetFromJsonAsync<JsonElement>("/api/public/site");
        Assert.False(main.GetProperty("matchedByHost").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await Client(host: "nao-existe.vitta.test").GetAsync("/api/public/site")).StatusCode);

        // Dominio proprio
        var site = new { enabled = true, host = $"www.{b.Slug}.com.br" };
        Assert.Equal(HttpStatusCode.NoContent, (await Client(b.Token).PutAsJsonAsync("/api/settings/site", site)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client(a.Token).PutAsJsonAsync("/api/settings/site", site)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await Client(a.Token).PutAsJsonAsync("/api/settings/site", new { enabled = true, host = $"{b.Slug}.vitta.test" })).StatusCode);
        var byOwnDomain = await Client(host: $"www.{b.Slug}.com.br").GetFromJsonAsync<JsonElement>("/api/public/site");
        Assert.Equal(b.Slug, byOwnDomain.GetProperty("brokerName").GetString());

        // Caddy: so emite certificado para enderecos conhecidos
        Assert.Equal(HttpStatusCode.OK, (await Client().GetAsync($"/api/public/site/domain-check?domain={a.Slug}.vitta.test")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client().GetAsync($"/api/public/site/domain-check?domain=www.{b.Slug}.com.br")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/api/public/site/domain-check?domain=qualquer.com")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/api/public/site/domain-check?domain=nao-existe.vitta.test")).StatusCode);
    }

    [Fact]
    public async Task DefaultTenant_KeepsWorking()
    {
        var admin = await LoginAsync("admin@corretora.test");
        var me = await Client(admin).GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Minha Corretora", me.GetProperty("tenantName").GetString());
        Assert.Equal(HttpStatusCode.OK, (await Client(admin).GetAsync("/api/clients")).StatusCode);
    }
}
