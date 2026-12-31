using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Vitta.IntegrationTests;

/// <summary>Area da Vitta (#11/#22) de ponta a ponta: suporte, modulos, IA, biblioteca de modelos, comunicados e auditoria.</summary>
public sealed class ApiPlatformTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";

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
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private async Task<(Guid Id, string Slug, string Token, HttpClient Super)> NewTenantAsync()
    {
        var slug = "plat-" + Guid.NewGuid().ToString("N")[..8];
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Corretora " + slug, slug, adminName = "Admin", adminEmail = $"admin@{slug}.test", adminPassword = Password, plan = "Large" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        // A senha provisoria nao impede a API; o front e quem obriga a trocar.
        return (id, slug, await LoginAsync($"admin@{slug}.test"), super);
    }

    [Fact]
    public async Task Support_EntersAsTenantAdmin_WithReason_AndIsAudited()
    {
        var t = await NewTenantAsync();

        var noReason = await t.Super.PostAsJsonAsync($"/api/platform/tenants/{t.Id}/support", new { reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        var res = await t.Super.PostAsJsonAsync($"/api/platform/tenants/{t.Id}/support", new { reason = "Ajuda com a importação" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("user").GetProperty("support").GetBoolean());
        var support = Client(body.GetProperty("accessToken").GetString());

        // Ve os dados da corretora como administrador, mas nao a area da Vitta.
        Assert.Equal(HttpStatusCode.OK, (await support.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await support.GetAsync("/api/settings/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await support.GetAsync("/api/platform/tenants")).StatusCode);
        var me = await support.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(me.GetProperty("support").GetBoolean());
        Assert.Equal("Corretora " + t.Slug, me.GetProperty("tenantName").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await support.PostAsync("/api/support/exit", null)).StatusCode);

        var audit = await t.Super.GetFromJsonAsync<JsonElement>($"/api/platform/audit?tenantId={t.Id}");
        var actions = audit.EnumerateArray().Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Contains("support.enter", actions);
        Assert.Contains("support.exit", actions);
        Assert.Contains("tenant.create", actions);
    }

    [Fact]
    public async Task ModuleOff_ApiRefusesWithClearError_AndMeListsModules()
    {
        var t = await NewTenantAsync();
        var admin = Client(t.Token);
        var me = await admin.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Contains("SocialAi", me.GetProperty("modules").EnumerateArray().Select(m => m.GetString()));

        var update = await t.Super.PutAsJsonAsync($"/api/platform/tenants/{t.Id}",
            new { name = "Corretora " + t.Slug, slug = t.Slug, status = "Active", domain = (string?)null, primaryAdminUserId = (Guid?)null, modules = new[] { "PortfolioAi" } });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var generate = await admin.PostAsJsonAsync("/api/social/posts/generate", new { days = 7 });
        Assert.Equal(HttpStatusCode.Forbidden, generate.StatusCode);
        var problem = await generate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("Fale com a Vitta", problem.GetProperty("detail").GetString());

        var info = await admin.GetFromJsonAsync<JsonElement>("/api/settings/ai");
        var social = info.GetProperty("modules").EnumerateArray().First(m => m.GetProperty("module").GetString() == "SocialAi");
        Assert.False(social.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task TenantTurnsAiOff_ApiRefusesOnlyAi_VittaSeesIt_AndTurnsBackOn()
    {
        var t = await NewTenantAsync();
        var other = await NewTenantAsync();
        var admin = Client(t.Token);
        async Task<JsonElement> Me() => await admin.GetFromJsonAsync<JsonElement>("/api/auth/me");
        async Task<JsonElement> Listed(Guid id) => (await t.Super.GetFromJsonAsync<JsonElement>("/api/platform/tenants"))
            .EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.False((await Me()).GetProperty("aiTurnedOff").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/settings/ai", new { enabled = false })).StatusCode);

        var generate = await admin.PostAsJsonAsync("/api/social/posts/generate", new { days = 7 });
        Assert.Equal(HttpStatusCode.Forbidden, generate.StatusCode);
        Assert.Contains("desligada pela sua corretora", (await generate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/prospects")).StatusCode); // o resto do plano continua
        var me = await Me();
        Assert.True(me.GetProperty("aiTurnedOff").GetBoolean());
        Assert.Contains("SocialAi", me.GetProperty("modules").EnumerateArray().Select(m => m.GetString())); // o plano nao muda
        Assert.Equal(JsonValueKind.String, (await Listed(t.Id)).GetProperty("aiTurnedOffAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Listed(other.Id)).GetProperty("aiTurnedOffAt").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/settings/ai", new { enabled = true })).StatusCode);
        Assert.False((await Me()).GetProperty("aiTurnedOff").GetBoolean());
        Assert.NotEqual(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/social/posts/generate", new { days = 7 })).StatusCode);

        var actions = (await t.Super.GetFromJsonAsync<JsonElement>($"/api/platform/audit?tenantId={t.Id}"))
            .EnumerateArray().Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Contains("ai.off", actions);
        Assert.Contains("ai.on", actions);
    }

    [Fact]
    public async Task TenantCannotChangeAi_OnlyVitta()
    {
        var t = await NewTenantAsync();
        // A corretora so liga e desliga (#24): escolher provedor/modelo e recusado e nao desliga nada.
        Assert.Equal(HttpStatusCode.BadRequest, (await Client(t.Token).PutAsJsonAsync("/api/settings/ai", new { provider = "Groq", model = "x", effort = "low" })).StatusCode);
        Assert.True((await Client(t.Token).GetFromJsonAsync<JsonElement>("/api/settings/ai")).GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(t.Token).PutAsJsonAsync("/api/platform/ai", new { provider = "Groq", model = "x", effort = "low" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await t.Super.PutAsJsonAsync("/api/platform/ai", new { provider = "Anthropic", model = "claude-haiku-5-5", effort = "medium" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await t.Super.PutAsJsonAsync($"/api/platform/tenants/{t.Id}/ai", new { provider = "Groq", model = "openai/gpt-oss-120b", effort = "high" })).StatusCode);
        var ai = await t.Super.GetFromJsonAsync<JsonElement>("/api/platform/ai");
        Assert.Equal("claude-haiku-5-5", ai.GetProperty("default").GetProperty("model").GetString());
        Assert.Contains(ai.GetProperty("overrides").EnumerateArray(), o => o.GetProperty("tenantId").GetGuid() == t.Id);
        var detail = await t.Super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{t.Id}");
        Assert.Equal("groq", detail.GetProperty("ai").GetProperty("provider").GetString());
    }

    [Fact]
    public async Task LibraryTemplate_IsVisibleToTenants_AndCanBeCopied()
    {
        var t = await NewTenantAsync();
        var name = "Prospects Vitta " + Guid.NewGuid().ToString("N")[..6];
        var created = await t.Super.PostAsJsonAsync("/api/platform/templates", new
        {
            name, kind = "Prospects", headerRow = 1, columns = new[] { new { field = "name", column = "Nome" }, new { field = "phone", column = "Celular" } },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var admin = Client(t.Token);
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/import-templates");
        var lib = list.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.True(lib.GetProperty("isLibrary").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/import-templates/{id}")).StatusCode);

        var copy = await admin.PostAsync($"/api/import-templates/{id}/copy", null);
        Assert.Equal(HttpStatusCode.Created, copy.StatusCode);
        var after = await admin.GetFromJsonAsync<JsonElement>("/api/import-templates");
        Assert.Contains(after.EnumerateArray(), x => x.GetProperty("name").GetString() == name + " (cópia)" && !x.GetProperty("isLibrary").GetBoolean());

        // Desativado na biblioteca: some para as corretoras.
        Assert.Equal(HttpStatusCode.NoContent, (await t.Super.PostAsync($"/api/platform/templates/{id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/import-templates/{id}")).StatusCode);
    }

    [Fact]
    public async Task Announcement_ShowsInApp_ForTenantUsers()
    {
        var t = await NewTenantAsync();
        var title = "Aviso " + Guid.NewGuid().ToString("N")[..6];
        var res = await t.Super.PostAsJsonAsync("/api/platform/announcements", new { title, body = "Manutenção no domingo.", showInApp = true, sendEmail = false });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var visible = await Client(t.Token).GetFromJsonAsync<JsonElement>("/api/announcements");
        Assert.Contains(visible.EnumerateArray(), a => a.GetProperty("title").GetString() == title);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(t.Token).GetAsync("/api/platform/announcements")).StatusCode);
    }

    [Fact]
    public async Task Dashboard_Health_Team_AndTenantDetail_Work()
    {
        var t = await NewTenantAsync();
        var dash = await t.Super.GetFromJsonAsync<JsonElement>("/api/platform/dashboard");
        Assert.True(dash.GetProperty("active").GetInt32() >= 1);
        var health = await t.Super.GetFromJsonAsync<JsonElement>("/api/platform/health");
        Assert.Contains(health.GetProperty("checks").EnumerateArray(), c => c.GetProperty("key").GetString() == "smtp");
        var team = await t.Super.GetFromJsonAsync<JsonElement>("/api/platform/team");
        Assert.Contains(team.EnumerateArray(), m => m.GetProperty("email").GetString() == "equipe@vitta.test");

        var detail = await t.Super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{t.Id}");
        var user = detail.GetProperty("users").EnumerateArray().Single();
        Assert.True(user.GetProperty("isPrimary").GetBoolean());
        var userId = user.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent,
            (await t.Super.PostAsJsonAsync($"/api/platform/tenants/{t.Id}/users/{userId}/reset-password", new { temporaryPassword = "Outra@senha9" })).StatusCode);
        // Ultimo administrador nao pode ser desativado.
        Assert.Equal(HttpStatusCode.BadRequest, (await t.Super.PostAsync($"/api/platform/tenants/{t.Id}/users/{userId}/deactivate", null)).StatusCode);
    }
}

/// <summary>Marca da corretora (#23): cor no cadastro, primeiro acesso, area da Vitta.</summary>
public sealed class ApiBrandTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";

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

    [Fact]
    public async Task Brand_FromSignupToFirstAccess_AndByVitta()
    {
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var slug = "marca-" + Guid.NewGuid().ToString("N")[..6];

        // Sem cor no cadastro: o administrador escolhe no primeiro acesso.
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Marca " + slug, slug, adminName = "Admin", adminEmail = $"a@{slug}.test", adminPassword = Password });
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var admin = Client(await LoginAsync($"a@{slug}.test"));
        var brand = await admin.GetFromJsonAsync<JsonElement>("/api/brand");
        Assert.False(brand.GetProperty("chosen").GetBoolean());
        Assert.NotEqual("#0f6e5c", brand.GetProperty("color").GetString());
        Assert.True(brand.GetProperty("suggestions").GetArrayLength() >= 6);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/settings/brand", new { color = "#fefefe" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/settings/brand", new { color = "#9F1239" })).StatusCode);
        brand = await admin.GetFromJsonAsync<JsonElement>("/api/brand");
        Assert.True(brand.GetProperty("chosen").GetBoolean());
        Assert.Equal("#9f1239", brand.GetProperty("color").GetString());
        Assert.Equal("#9f1239", (await admin.GetFromJsonAsync<JsonElement>("/api/settings/site")).GetProperty("accentColor").GetString());

        // A equipe da Vitta tambem define (e fica na auditoria).
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync($"/api/platform/tenants/{id}/brand", new { color = "#334155" })).StatusCode);
        var detail = await super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{id}");
        Assert.Equal("#334155", detail.GetProperty("brand").GetProperty("color").GetString());
        Assert.Contains(detail.GetProperty("audit").EnumerateArray(), a => a.GetProperty("action").GetString() == "tenant.brand");
    }

    [Fact]
    public async Task Brand_ChosenAtSignup_DoesNotAskAgain()
    {
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var slug = "cor-" + Guid.NewGuid().ToString("N")[..6];
        await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Cor " + slug, slug, adminName = "Admin", adminEmail = $"a@{slug}.test", adminPassword = Password, brandColor = "#6d28d9" });

        var brand = await Client(await LoginAsync($"a@{slug}.test")).GetFromJsonAsync<JsonElement>("/api/brand");
        Assert.True(brand.GetProperty("chosen").GetBoolean());
        Assert.Equal("#6d28d9", brand.GetProperty("color").GetString());
    }
}

/// <summary>Planos (#18): catalogo, plano da corretora, Meu plano, modulo de prospeccao e analise mensal.</summary>
public sealed class ApiPlanTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";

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

    private async Task<(HttpClient Super, Guid Id, HttpClient Admin)> CreateAsync(string plan, string status = "Active")
    {
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var slug = "plano-" + Guid.NewGuid().ToString("N")[..6];
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Plano " + slug, slug, adminName = "Admin", adminEmail = $"a@{slug}.test", adminPassword = Password, status, plan });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return (super, id, Client(await LoginAsync($"a@{slug}.test")));
    }

    [Fact]
    public async Task SmallPlan_GrowthOff_ApiRefuses_AndMyPlanShowsLimits()
    {
        var (super, id, admin) = await CreateAsync("Small");

        var prospects = await admin.GetAsync("/api/prospects");
        Assert.Equal(HttpStatusCode.Forbidden, prospects.StatusCode);
        Assert.Contains("Prospecção", (await prospects.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/referrals")).StatusCode);

        var mine = await admin.GetFromJsonAsync<JsonElement>("/api/my-plan");
        var status = mine.GetProperty("status");
        Assert.Equal("Small", status.GetProperty("tier").GetString());
        Assert.Equal(300, status.GetProperty("maxPolicies").GetInt32());
        Assert.Equal(2, status.GetProperty("includedUsers").GetInt32());
        Assert.Equal("Monthly", status.GetProperty("analysisFrequency").GetString());
        Assert.Equal(117m, status.GetProperty("price").GetProperty("monthly").GetDecimal());
        Assert.Equal(3, mine.GetProperty("options").GetArrayLength());

        // A Vitta muda para Media: prospeccao liberada; fundador com preco garantido.
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync($"/api/platform/tenants/{id}/plan",
            new { tier = "Medium", cycle = "Annual", founder = 117m })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/prospects")).StatusCode);
        var plan = await super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{id}/plan");
        Assert.Equal("Medium", plan.GetProperty("tier").GetString());
        Assert.Equal(117m, plan.GetProperty("price").GetProperty("monthly").GetDecimal());
        Assert.Equal(1170m, plan.GetProperty("price").GetProperty("annualTotal").GetDecimal());
        Assert.True(plan.GetProperty("founderUntil").GetString() is not null);
    }

    [Fact]
    public async Task Trial_EverythingOn_WithEndDate()
    {
        var (super, id, admin) = await CreateAsync("Small", "Trial");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/prospects")).StatusCode);
        var status = (await admin.GetFromJsonAsync<JsonElement>("/api/my-plan")).GetProperty("status");
        Assert.True(status.GetProperty("inTrial").GetBoolean());
        Assert.Equal(14, status.GetProperty("trialDaysLeft").GetInt32());

        // Teste vencido: valem os modulos do plano.
        await super.PutAsJsonAsync($"/api/platform/tenants/{id}/plan", new { tier = "Small", cycle = "Monthly", trialEndsAt = DateTimeOffset.UtcNow.AddDays(-1) });
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/prospects")).StatusCode);
        Assert.True((await admin.GetFromJsonAsync<JsonElement>("/api/my-plan")).GetProperty("status").GetProperty("trialExpired").GetBoolean());
    }

    [Fact]
    public async Task Catalog_IsEditable_AndValidated()
    {
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var dto = await super.GetFromJsonAsync<JsonElement>("/api/platform/plans");
        var catalog = System.Text.Json.Nodes.JsonNode.Parse(dto.GetProperty("catalog").GetRawText())!;
        catalog["trialDays"] = 21;
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync("/api/platform/plans", catalog)).StatusCode);
        Assert.Equal(21, (await super.GetFromJsonAsync<JsonElement>("/api/platform/plans")).GetProperty("catalog").GetProperty("trialDays").GetInt32());

        catalog["plans"]![1]!["maxPolicies"] = 10;
        Assert.Equal(HttpStatusCode.BadRequest, (await super.PutAsJsonAsync("/api/platform/plans", catalog)).StatusCode);

        catalog["plans"]![1]!["maxPolicies"] = 1500;
        catalog["trialDays"] = 14;
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync("/api/platform/plans", catalog)).StatusCode);
    }
}

/// <summary>Propostas (#21): sugestao, envio, pagina publica, PDF, aceite cria a corretora com teste gratis.</summary>
public sealed class ApiProposalTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";

    private HttpClient Client(string? token = null)
    {
        var http = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://vitta.test") });
        if (token is not null)
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http;
    }

    private async Task<HttpClient> SuperAsync()
    {
        var res = await Client().PostAsJsonAsync("/api/auth/login", new { email = "equipe@vitta.test", password = Password });
        return Client((await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString());
    }

    private static object Lead(string broker, string email, int policies = 800, int users = 6, bool social = false) =>
        new { brokerName = broker, contactName = "Paula Souza", email, phone = "(21) 99999-1234", activePolicies = policies, users, insurers = "MAG, Icatu", wantsAi = true, wantsSocial = social };

    [Fact]
    public async Task Suggest_ClassifiesSize_AndSocialPushesToLarge()
    {
        var super = await SuperAsync();
        var s = await (await super.PostAsJsonAsync("/api/platform/proposals/suggest", Lead("X", "x@x.test"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Medium", s.GetProperty("classifiedTier").GetString());
        var terms = s.GetProperty("terms");
        Assert.True(terms.GetProperty("founder").GetBoolean());
        Assert.Equal(117m, terms.GetProperty("monthlyPrice").GetDecimal());
        Assert.Equal(1, terms.GetProperty("extraUsers").GetInt32());

        var social = await (await super.PostAsJsonAsync("/api/platform/proposals/suggest", Lead("X", "x@x.test", 200, 2, social: true))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Small", social.GetProperty("classifiedTier").GetString());
        Assert.Equal("Large", social.GetProperty("terms").GetProperty("tier").GetString());
    }

    [Fact]
    public async Task FullFlow_Create_Send_View_Pdf_Accept()
    {
        var super = await SuperAsync();
        var email = $"paula{Guid.NewGuid():N}"[..14] + "@corretora.test";
        var suggestion = await (await super.PostAsJsonAsync("/api/platform/proposals/suggest", Lead("Corretora Ária & Filhos", email))).Content.ReadFromJsonAsync<JsonElement>();
        var created = await super.PostAsJsonAsync("/api/platform/proposals",
            new { lead = Lead("Corretora Ária & Filhos", email), terms = suggestion.GetProperty("terms"), validUntil = (DateOnly?)null });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // WhatsApp: marca como enviada e devolve o texto pronto com o link.
        var sent = await (await super.PostAsJsonAsync($"/api/platform/proposals/{id}/send", new { email = false })).Content.ReadFromJsonAsync<JsonElement>();
        var link = sent.GetProperty("link").GetString()!;
        Assert.Contains("/proposta/", link);
        Assert.Contains("Ária", sent.GetProperty("whatsAppText").GetString());
        var token = link[(link.LastIndexOf('/') + 1)..];

        var anon = Client();
        var pub = await anon.GetFromJsonAsync<JsonElement>($"/api/public/proposals/{token}");
        Assert.Equal("Média", pub.GetProperty("plan").GetProperty("name").GetString());
        Assert.Equal("Viewed", (await super.GetFromJsonAsync<JsonElement>($"/api/platform/proposals/{id}")).GetProperty("item").GetProperty("status").GetString());

        var pdf = await anon.GetAsync($"/api/public/proposals/{token}/pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        // A corretora aceita pelo link: vira corretora em teste gratis, plano Media com preco de fundador.
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/public/proposals/{token}/accept", new { acceptTerms = false })).StatusCode);
        var accepted = await anon.PostAsJsonAsync($"/api/public/proposals/{token}/accept", new { acceptTerms = true });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var a = await accepted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("corretora-aria-filhos", a.GetProperty("slug").GetString());
        Assert.Equal(JsonValueKind.Null, a.GetProperty("temporaryPassword").ValueKind);
        var tenantId = a.GetProperty("tenantId").GetGuid();
        var plan = await super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{tenantId}/plan");
        Assert.True(plan.GetProperty("inTrial").GetBoolean());
        Assert.Equal(117m, plan.GetProperty("founderPrice").GetDecimal());

        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync($"/api/public/proposals/{token}/accept", new { acceptTerms = true })).StatusCode);
        var list = await super.GetFromJsonAsync<JsonElement>("/api/platform/proposals");
        Assert.Contains(list.EnumerateArray(), p => p.GetProperty("id").GetGuid() == id && p.GetProperty("status").GetString() == "Accepted");
    }

    [Fact]
    public async Task Decline_AndUnknownToken()
    {
        var super = await SuperAsync();
        var suggestion = await (await super.PostAsJsonAsync("/api/platform/proposals/suggest", Lead("Recusa", "r@r.test"))).Content.ReadFromJsonAsync<JsonElement>();
        var id = (await (await super.PostAsJsonAsync("/api/platform/proposals",
            new { lead = Lead("Recusa", "r@r.test"), terms = suggestion.GetProperty("terms") })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await super.PostAsJsonAsync($"/api/platform/proposals/{id}/decline", new { reason = "Achou caro" })).StatusCode);
        Assert.Equal("Achou caro", (await super.GetFromJsonAsync<JsonElement>($"/api/platform/proposals/{id}")).GetProperty("declineReason").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/api/public/proposals/nao-existe")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/api/platform/proposals")).StatusCode);
    }
}

/// <summary>Cobranca (#19) com o gateway simulado e webhooks no formato do Asaas.</summary>
public sealed class ApiBillingTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";
    private const string WebhookToken = "token-do-webhook-de-teste";
    private const string Cpf = "529.982.247-25";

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

    private async Task<(HttpClient Super, Guid Id, HttpClient Admin)> CreateAsync(string status = "Active")
    {
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var slug = "cobra-" + Guid.NewGuid().ToString("N")[..6];
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Cobrança " + slug, slug, adminName = "Admin", adminEmail = $"a@{slug}.test", adminPassword = Password, status, plan = "Medium" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return (super, id, Client(await LoginAsync($"a@{slug}.test")));
    }

    private async Task<HttpResponseMessage> WebhookAsync(string json, string? token = WebhookToken)
    {
        var http = Client();
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook") { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        if (token is not null)
        {
            req.Headers.Add("asaas-access-token", token);
        }

        return await http.SendAsync(req);
    }

    private static string Payment(string evt, string id, Guid tenant, string status, DateOnly due, decimal value = 197) =>
        JsonSerializer.Serialize(new
        {
            @event = evt,
            payment = new
            {
                id, customer = "cus_x", subscription = "sub_x", value, billingType = "PIX", status, dueDate = due.ToString("yyyy-MM-dd"),
                paymentDate = status == "RECEIVED" ? DateTime.UtcNow.ToString("yyyy-MM-dd") : null, invoiceUrl = "https://sandbox.asaas.com/i/" + id,
                externalReference = tenant.ToString(), description = "Vitta - plano Média (mensal)",
            },
        });

    private static Task<HttpResponseMessage> WriteAsync(HttpClient admin) =>
        admin.PostAsJsonAsync("/api/clients", new { name = "Cliente teste", document = (string?)null });

    [Fact]
    public async Task Admin_StartsSubscription_ThenOverdue_GoesReadOnly_AndPaymentUnlocks()
    {
        var (_, id, admin) = await CreateAsync();
        var start = await admin.PostAsJsonAsync("/api/my-plan/billing/start", new { method = "Pix", taxId = Cpf });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var b = await start.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Simulated", b.GetProperty("mode").GetString());
        var sub = b.GetProperty("subscription");
        Assert.Equal("Ok", sub.GetProperty("state").GetString());
        Assert.Equal(197m, sub.GetProperty("amount").GetDecimal());
        Assert.Equal("***.982.247-**", sub.GetProperty("taxId").GetString());
        var invoices = b.GetProperty("invoices").EnumerateArray().ToList();
        Assert.Contains(invoices, i => i.GetProperty("kind").GetString() == "Setup" && i.GetProperty("amount").GetDecimal() == 300m);
        Assert.Contains(invoices, i => i.GetProperty("kind").GetString() == "Subscription" && i.GetProperty("status").GetString() == "Pending");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/my-plan/billing/start", new { method = "Pix", taxId = Cpf })).StatusCode);

        // Venceu ha 3 dias: aviso, ainda edita.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(Payment("PAYMENT_OVERDUE", "pay_a1", id, "OVERDUE", today.AddDays(-3)))).StatusCode);
        var warn = await admin.GetFromJsonAsync<JsonElement>("/api/my-plan/billing");
        Assert.Equal("Warning", warn.GetProperty("subscription").GetProperty("state").GetString());
        var limit = warn.GetProperty("readOnlyAfterDays").GetInt32(); // outro teste da classe pode mudar a regra
        Assert.Equal(limit - 3, warn.GetProperty("subscription").GetProperty("readOnlyInDays").GetInt32());
        Assert.NotEqual(HttpStatusCode.Forbidden, (await WriteAsync(admin)).StatusCode);

        // Fatura mais antiga venceu alem do limite: so leitura (le, mas nao grava; nada e apagado).
        await WebhookAsync(Payment("PAYMENT_OVERDUE", "pay_a0", id, "OVERDUE", today.AddDays(-limit - 2)));
        var blocked = await WriteAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("só leitura", await blocked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/my-plan/billing")).StatusCode);

        // Pagou as duas: volta a editar.
        await WebhookAsync(Payment("PAYMENT_RECEIVED", "pay_a0", id, "RECEIVED", today.AddDays(-limit - 2)));
        await WebhookAsync(Payment("PAYMENT_RECEIVED", "pay_a1", id, "RECEIVED", today.AddDays(-3)));
        var ok = await admin.GetFromJsonAsync<JsonElement>("/api/my-plan/billing");
        Assert.Equal("Ok", ok.GetProperty("subscription").GetProperty("state").GetString());
        Assert.NotEqual(HttpStatusCode.Forbidden, (await WriteAsync(admin)).StatusCode);
    }

    [Fact]
    public async Task Webhook_RequiresToken_AndIgnoresUnknownCharges()
    {
        var body = Payment("PAYMENT_RECEIVED", "pay_zz", Guid.NewGuid(), "RECEIVED", DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(body, token: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(body, token: "errado")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await WebhookAsync("não é json")).StatusCode);
    }

    [Fact]
    public async Task Super_StartsForTrialTenant_PaymentEndsTrial_CancelMakesReadOnly_FinanceShowsIt()
    {
        var (super, id, admin) = await CreateAsync(status: "Trial");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await super.PostAsJsonAsync($"/api/platform/tenants/{id}/billing/start", new { method = "Boleto", taxId = "111.111.111-11" })).StatusCode);
        var start = await super.PostAsJsonAsync($"/api/platform/tenants/{id}/billing/start", new { method = "Boleto", taxId = "11.222.333/0001-81", setupFee = 0 });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var b = await start.Content.ReadFromJsonAsync<JsonElement>();
        var first = b.GetProperty("invoices").EnumerateArray().Single();
        Assert.Equal("Subscription", first.GetProperty("kind").GetString());

        // Gateway simulado: a equipe "paga" a fatura -> corretora sai do teste gratis.
        Assert.Equal(HttpStatusCode.NoContent,
            (await super.PostAsJsonAsync($"/api/platform/finance/invoices/{first.GetProperty("id").GetGuid()}/simulate", new { status = "Paid" })).StatusCode);
        var tenant = await super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{id}");
        Assert.Equal("Active", tenant.GetProperty("tenant").GetProperty("status").GetString());

        var finance = await super.GetFromJsonAsync<JsonElement>("/api/platform/finance");
        Assert.True(finance.GetProperty("receivedThisMonth").GetDecimal() >= 197m);
        Assert.Contains(finance.GetProperty("subscriptions").EnumerateArray(), s => s.GetProperty("tenantId").GetGuid() == id);

        Assert.Equal(HttpStatusCode.NoContent, (await super.PostAsJsonAsync($"/api/platform/tenants/{id}/billing/cancel", new { reason = "Pediu para sair" })).StatusCode);
        var blocked = await WriteAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("cancelada", await blocked.Content.ReadAsStringAsync());
        finance = await super.GetFromJsonAsync<JsonElement>("/api/platform/finance");
        Assert.Contains(finance.GetProperty("canceled").EnumerateArray(), s => s.GetProperty("tenantId").GetGuid() == id && s.GetProperty("cancelReason").GetString() == "Pediu para sair");

        // Regras: dias ate so leitura e nota fiscal.
        var rules = new { readOnlyAfterDays = 15, serviceInvoiceEnabled = true, serviceDescription = "Licença Vitta", municipalServiceCode = "01.07", issRate = 2, serviceInvoiceNotes = (string?)null };
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync("/api/platform/finance/settings", rules)).StatusCode);
        Assert.Equal(15, (await super.GetFromJsonAsync<JsonElement>("/api/platform/finance")).GetProperty("settings").GetProperty("readOnlyAfterDays").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await super.PutAsJsonAsync("/api/platform/finance/settings", rules with { readOnlyAfterDays = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/platform/finance")).StatusCode);
    }
}

/// <summary>Pronto para vender (#20): cadastro pelo site, termos (LGPD), precos, exportar e cancelar.</summary>
public sealed class ApiAccountTests(ApiTenancyTests.Api api) : IClassFixture<ApiTenancyTests.Api>
{
    private const string Password = "Senha@forte1";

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

    private static object Signup(string email, bool accept = true, string? website = null) => new
    {
        brokerName = "Corretora Sol & Mar", adminName = "Bia Souza", email, phone = "(21) 98888-7777", password = Password, activePolicies = 2000, users = 8,
        acceptTerms = accept, website,
    };

    [Fact]
    public async Task Signup_CreatesTrialTenant_LogsIn_RecordsTerms()
    {
        var email = $"bia{Guid.NewGuid():N}"[..12] + "@solmar.test";
        var anon = Client();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/public/signup", Signup(email, accept: false))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/public/signup", Signup(email, website: "http://spam"))).StatusCode);

        var res = await anon.PostAsJsonAsync("/api/public/signup", Signup(email));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var login = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(login.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
        var admin = Client(login.GetProperty("accessToken").GetString());

        var plan = await admin.GetFromJsonAsync<JsonElement>("/api/my-plan");
        Assert.True(plan.GetProperty("status").GetProperty("inTrial").GetBoolean());
        Assert.Equal("Large", plan.GetProperty("status").GetProperty("tier").GetString()); // 2.000 apolices
        Assert.False((await admin.GetFromJsonAsync<JsonElement>("/api/legal/status")).GetProperty("needsAcceptance").GetBoolean());

        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync("/api/public/signup", Signup(email))).StatusCode);
        var plans = await anon.GetFromJsonAsync<JsonElement>("/api/public/plans");
        Assert.Equal(3, plans.GetProperty("plans").GetArrayLength());
    }

    [Fact]
    public async Task TenantCreatedByVitta_AcceptsTerms_Exports_Cancels_AndVittaReactivates()
    {
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var slug = "conta-" + Guid.NewGuid().ToString("N")[..6];
        var created = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Conta " + slug, slug, adminName = "Admin", adminEmail = $"a@{slug}.test", adminPassword = Password, plan = "Large" });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var admin = Client(await LoginAsync($"a@{slug}.test"));

        Assert.True((await admin.GetFromJsonAsync<JsonElement>("/api/legal/status")).GetProperty("needsAcceptance").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync("/api/legal/accept", null)).StatusCode);
        Assert.False((await admin.GetFromJsonAsync<JsonElement>("/api/legal/status")).GetProperty("needsAcceptance").GetBoolean());

        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/clients", new { fullName = "Cliente Exportado", cpf = "529.982.247-25" })).StatusCode);
        await AssertExportAsync(admin);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/account/cancel", new { reason = "x", confirmName = "outra" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/account/cancel", new { reason = "Fechamos a corretora", confirmName = $"conta {slug}" })).StatusCode);

        // Cancelada: so leitura, mas ainda le e exporta (nada e apagado).
        var blocked = await admin.PostAsJsonAsync("/api/clients", new { fullName = "Outro", cpf = "111.444.777-35" });
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("cancelada", await blocked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/clients")).StatusCode);
        await AssertExportAsync(admin);
        var detail = await super.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{id}");
        Assert.Equal("Fechamos a corretora", detail.GetProperty("tenant").GetProperty("cancelReason").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await super.PostAsync($"/api/platform/tenants/{id}/reactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/clients", new { fullName = "Voltou", cpf = "111.444.777-35" })).StatusCode);
    }

    private static async Task AssertExportAsync(HttpClient admin)
    {
        var res = await admin.GetAsync("/api/account/export");
        Assert.Equal("application/zip", res.Content.Headers.ContentType!.MediaType);
        using var zip = new System.IO.Compression.ZipArchive(await res.Content.ReadAsStreamAsync());
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("LEIA-ME.txt", names);
        Assert.Contains("users.json", names);
        var clientsCsv = names.Single(n => n == "clients.csv");
        using var reader = new StreamReader(zip.GetEntry(clientsCsv)!.Open());
        Assert.Contains("Cliente Exportado", await reader.ReadToEndAsync());
        using var users = new StreamReader(zip.GetEntry("users.json")!.Open());
        Assert.DoesNotContain("PasswordHash", await users.ReadToEndAsync());
    }
}
