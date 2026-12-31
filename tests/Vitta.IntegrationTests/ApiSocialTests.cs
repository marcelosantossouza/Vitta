using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Web;
using Mediator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Social;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Social;
using Vitta.Domain.Social;

namespace Vitta.IntegrationTests;

/// <summary>
/// Postador de ponta a ponta (SQLite temporario, redes simuladas, IA falsa): preferencias, gerar, aprovar, conectar
/// pelo OAuth, publicar, arte publica assinada e isolamento entre corretoras.
/// </summary>
public sealed class ApiSocialTests : IClassFixture<ApiSocialTests.Api>
{
    private const string Password = "Senha@forte1";

    public sealed class Api : WebApplicationFactory<Program>
    {
        private readonly TestDatabase _db = new();
        public FakeSocialAi Ai { get; } = new();
        public FakeStockPhotos Photos { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:Provider", "Sqlite");
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("ConnectionStrings:Vitta", _db.ConnectionString);
            builder.UseSetting("Auth:Jwt:Key", "chave-de-teste-com-pelo-menos-32-caracteres!!");
            builder.UseSetting("Auth:SeedAdmin:Email", "admin@corretora.test");
            builder.UseSetting("Auth:SeedAdmin:Password", Password);
            builder.UseSetting("Auth:SuperAdmin:Email", "equipe@vitta.test");
            builder.UseSetting("Auth:SuperAdmin:Password", Password);
            builder.UseSetting("Tenancy:BaseDomain", "vitta.test");
            builder.UseSetting("Tenancy:DefaultSlug", "corretora");
            builder.UseSetting("Social:DryRun", "true");
            builder.UseSetting("Social:TokenKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("Social:PublicBaseUrl", "https://vitta.test");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IAiService>(Ai);
                services.AddSingleton<IStockPhotoService>(Photos);
                // Os agendadores nao rodam nos testes: o teste chama a rodada de publicacao quando quer.
                foreach (var hosted in services.Where(d => d.ServiceType == typeof(IHostedService)).ToList())
                {
                    services.Remove(hosted);
                }
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            _db.Dispose();
        }
    }

    private readonly Api _api;

    public ApiSocialTests(Api api) => _api = api;

    private HttpClient Client(string? token = null)
    {
        var http = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://vitta.test"), AllowAutoRedirect = false });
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

    private async Task<(Guid Id, HttpClient Http)> NewTenantAsync()
    {
        var slug = "corretora-" + Guid.NewGuid().ToString("N")[..8];
        var super = Client(await LoginAsync("equipe@vitta.test"));
        var res = await super.PostAsJsonAsync("/api/platform/tenants",
            new { name = "Corretora " + slug, slug, adminName = "Admin", adminEmail = $"admin@{slug}.test", adminPassword = Password, plan = "Large" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return (id, Client(await LoginAsync($"admin@{slug}.test")));
    }

    private static object Settings(string[]? channels = null, bool usePhotos = true) => new
    {
        usePhotos,
        insurerIds = Array.Empty<Guid>(),
        insuranceTypes = new[] { "vida", "acidentes" },
        generalTopics = new[] { "Planejamento financeiro da família" },
        postsPerWeek = 7,
        weekdays = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" },
        postTime = "10:00",
        tone = "Friendly",
        hashtags = new[] { "#corretora" },
        defaultChannels = channels ?? ["Facebook", "Instagram", "GoogleBusiness"],
        autoGenerate = false,
        autoGenerateDays = 14,
    };

    private static object Site(string? susep) => new
    {
        enabled = false, susep, accentColor = "#1d4ed8", instagram = "@corretora.teste",
    };

    private static object ManualPost(DateTimeOffset at, string[] channels) => new
    {
        scheduledFor = at,
        topicKind = "General",
        topicLabel = "Dicas",
        headline = "Proteja quem você ama",
        subtitle = "Converse com a gente",
        caption = "Seguro de vida é planejamento.",
        googleSummary = "Seguro de vida é planejamento.",
        hashtags = new[] { "#vida" },
        channels,
    };

    /// <summary>Conecta Meta e Google pelo fluxo simulado (o "login" volta direto para o callback).</summary>
    private static async Task ConnectAsync(HttpClient http, string network)
    {
        var start = await http.PostAsJsonAsync($"/api/social/accounts/{network}/connect", new { returnUrl = "http://localhost:4300/configuracoes" });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var url = (await start.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("authorizeUrl").GetString()!;
        Assert.StartsWith($"https://vitta.test/api/social/oauth/{network.ToLowerInvariant()}/callback?code=dryrun", url);

        var callback = await http.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("http://localhost:4300/configuracoes?redes=conectado", callback.Headers.Location!.ToString());
    }

    private async Task<SocialPublishSummary> PublishNowAsync(Guid tenantId)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new PublishDueSocialPostsCommand());
    }

    [Fact]
    public async Task FullFlow_Generate_Approve_Connect_Publish()
    {
        var (tenantId, http) = await NewTenantAsync();

        // Sem preferencias, gerar avisa.
        var noSettings = await http.PostAsJsonAsync("/api/social/posts/generate", new { days = 7 });
        Assert.Equal(HttpStatusCode.BadRequest, noSettings.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/social/settings", Settings())).StatusCode);
        var generated = await http.PostAsJsonAsync("/api/social/posts/generate", new { days = 3 });
        Assert.Equal(HttpStatusCode.OK, generated.StatusCode);
        var ids = (await generated.Content.ReadFromJsonAsync<Guid[]>())!;
        Assert.InRange(ids.Length, 2, 4); // +1 se uma data especial cair no periodo
        Assert.Equal(["#corretora"], _api.Ai.LastRequest!.Hashtags);

        var post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{ids[0]}");
        Assert.Equal("Draft", post.GetProperty("status").GetString());
        Assert.Equal(3, post.GetProperty("targets").GetArrayLength());

        // Aprovar exige SUSEP no Site e as redes conectadas.
        var noSusep = await http.PostAsync($"/api/social/posts/{ids[0]}/approve", null);
        Assert.Equal(HttpStatusCode.BadRequest, noSusep.StatusCode);
        Assert.Contains("SUSEP", await noSusep.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/settings/site", Site("202012345"))).StatusCode);
        var notConnected = await http.PostAsync($"/api/social/posts/{ids[0]}/approve", null);
        Assert.Contains("Conecte", await notConnected.Content.ReadAsStringAsync());

        await ConnectAsync(http, "Meta");
        await ConnectAsync(http, "Google");
        var accounts = await http.GetFromJsonAsync<JsonElement>("/api/social/accounts");
        Assert.Equal(3, accounts.GetProperty("accounts").GetArrayLength());
        Assert.True(accounts.GetProperty("checklist").GetProperty("susep").GetBoolean());
        Assert.DoesNotContain("dryrun-page", accounts.GetRawText()); // tokens nunca saem da API

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{ids[0]}/approve", null)).StatusCode);

        // Post para agora: aprovar e publicar.
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow, ["Facebook", "Instagram", "GoogleBusiness"]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var nowId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{nowId}/approve", null)).StatusCode);

        var summary = await PublishNowAsync(tenantId);
        Assert.Equal(3, summary.Published);

        var published = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{nowId}");
        Assert.Equal("Published", published.GetProperty("status").GetString());
        Assert.All(published.GetProperty("targets").EnumerateArray(), t =>
        {
            Assert.Equal("Published", t.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.String, t.GetProperty("publishedAt").ValueKind);
        });
        Assert.EndsWith("SUSEP nº 202012345", published.GetProperty("finalCaption").GetString());

        // O post de amanha nao saiu.
        Assert.Equal("Approved", (await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{ids[0]}")).GetProperty("status").GetString());

        // Publicado nao pode ser editado.
        Assert.Equal(HttpStatusCode.Conflict,
            (await http.PutAsJsonAsync($"/api/social/posts/{nowId}", ManualPost(DateTimeOffset.UtcNow.AddDays(1), ["Facebook"]))).StatusCode);
    }

    [Fact]
    public async Task Art_PreviewAndPublicUrl_RequireValidSignature()
    {
        var (tenantId, http) = await NewTenantAsync();
        await http.PutAsJsonAsync("/api/settings/site", Site("202012345"));
        await ConnectAsync(http, "Meta");
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow.AddHours(2), ["Instagram"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var art = await http.GetAsync($"/api/social/posts/{id}/art/Feed");
        Assert.Equal("image/png", art.Content.Headers.ContentType!.MediaType);

        var preview = await http.PostAsJsonAsync("/api/social/art/preview", new { headline = "Teste", variant = "Google" });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);

        string publicUrl;
        await using (var scope = _api.Services.CreateAsyncScope())
        {
            publicUrl = scope.ServiceProvider.GetRequiredService<SocialArtService>().PublicUrl(id, PostArtVariant.Feed, 1);
        }

        var path = new Uri(publicUrl).PathAndQuery;
        // Rascunho: a arte publica ainda nao existe.
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(path)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);
        var ok = await Client().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("image/png", ok.Content.Headers.ContentType!.MediaType);

        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(path[..^2] + "xx")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(path.Replace("v=1", "v=2"))).StatusCode);
        _ = tenantId;
    }

    [Fact]
    public async Task Connect_WithSeveralPages_AsksToChoose()
    {
        var (_, http) = await NewTenantAsync();
        var start = await http.PostAsJsonAsync("/api/social/accounts/Meta/connect", new { returnUrl = "http://localhost:4300/configuracoes" });
        var url = (await start.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("authorizeUrl").GetString()!;

        var callback = await http.GetAsync(url.Replace("code=dryrun", "code=dryrun-multi"));
        var location = callback.Headers.Location!;
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal("escolher", query["redes"]);
        var requestId = query["pedido"]!;

        var request = await http.GetFromJsonAsync<JsonElement>($"/api/social/accounts/requests/{requestId}");
        Assert.Equal(2, request.GetProperty("options").GetArrayLength());
        Assert.DoesNotContain("dryrun-page", request.GetRawText());

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/accounts/requests/{requestId}", new { optionId = "1002" })).StatusCode);
        var accounts = await http.GetFromJsonAsync<JsonElement>("/api/social/accounts");
        var list = accounts.GetProperty("accounts").EnumerateArray().ToList();
        Assert.Single(list); // a Pagina 1002 nao tem Instagram
        Assert.Equal("Outra Página", list[0].GetProperty("displayName").GetString());

        // O pedido e usado uma vez so.
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/social/accounts/requests/{requestId}")).StatusCode);
    }

    [Fact]
    public async Task Callback_WithTamperedOrForeignState_DoesNotConnect()
    {
        var (_, http) = await NewTenantAsync();
        var start = await http.PostAsJsonAsync("/api/social/accounts/Google/connect", new { returnUrl = "http://localhost:4300/configuracoes" });
        var url = (await start.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("authorizeUrl").GetString()!;

        var tampered = await Client().GetAsync(url[..^4] + "AAAA");
        Assert.Contains("redes=erro", tampered.Headers.Location!.ToString());

        // State do Google usado no callback da Meta.
        var wrongNetwork = await Client().GetAsync(url.Replace("/oauth/google/", "/oauth/meta/"));
        Assert.Contains("redes=erro", wrongNetwork.Headers.Location!.ToString());

        var accounts = await http.GetFromJsonAsync<JsonElement>("/api/social/accounts");
        Assert.Equal(0, accounts.GetProperty("accounts").GetArrayLength());
    }

    [Fact]
    public async Task Connect_RejectsReturnUrlOfAnotherSite()
    {
        var (_, http) = await NewTenantAsync();
        var res = await http.PostAsJsonAsync("/api/social/accounts/Meta/connect", new { returnUrl = "https://site-malicioso.example/roubar" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task PostsAndAccounts_ArePerTenant()
    {
        var (_, a) = await NewTenantAsync();
        var (_, b) = await NewTenantAsync();
        await ConnectAsync(a, "Meta");
        var created = await a.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow.AddDays(1), ["Facebook"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/social/posts/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsync($"/api/social/posts/{id}/discard", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/social/posts/{id}/art/Feed")).StatusCode);
        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(5).ToString("O"));
        Assert.Equal(0, (await b.GetFromJsonAsync<JsonElement>($"/api/social/posts?from={from}&to={to}")).GetArrayLength());
        Assert.Equal(1, (await a.GetFromJsonAsync<JsonElement>($"/api/social/posts?from={from}&to={to}")).GetArrayLength());
        Assert.Equal(0, (await b.GetFromJsonAsync<JsonElement>("/api/social/accounts")).GetProperty("accounts").GetArrayLength());
    }

    [Fact]
    public async Task DisconnectedAccount_FailsThePost_WithoutRetrying()
    {
        var (tenantId, http) = await NewTenantAsync();
        await http.PutAsJsonAsync("/api/settings/site", Site("202012345"));
        await ConnectAsync(http, "Meta");
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow, ["Facebook"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await http.PostAsync($"/api/social/posts/{id}/approve", null);
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync("/api/social/accounts/Meta")).StatusCode);

        var summary = await PublishNowAsync(tenantId);

        Assert.Equal(1, summary.Failed);
        var post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal("Failed", post.GetProperty("status").GetString());
        Assert.Contains("não está conectado", post.GetProperty("targets")[0].GetProperty("lastError").GetString());

        // Reconectou: "tentar de novo" publica.
        await ConnectAsync(http, "Meta");
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/retry", null)).StatusCode);
        Assert.Equal(1, (await PublishNowAsync(tenantId)).Published);
    }

    [Fact]
    public async Task Rewrite_And_AiOffline()
    {
        var (_, http) = await NewTenantAsync();
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow.AddDays(1), ["Facebook"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/posts/{id}/rewrite", new { instruction = "mais curto" })).StatusCode);
        var post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal("Título refeito", post.GetProperty("headline").GetString());
        Assert.Equal("mais curto", _api.Ai.LastRewrite!.Instruction);

        _api.Ai.Offline = true;
        try
        {
            var offline = await http.PostAsJsonAsync($"/api/social/posts/{id}/rewrite", new { instruction = "x" });
            Assert.Equal(HttpStatusCode.BadRequest, offline.StatusCode);
            Assert.Contains("IA", await offline.Content.ReadAsStringAsync());
        }
        finally
        {
            _api.Ai.Offline = false;
        }
    }

    [Fact]
    public async Task Photos_AutoPickedOnGenerate_ChangedAndRemovedInEditor()
    {
        var (_, http) = await NewTenantAsync();
        await http.PutAsJsonAsync("/api/settings/site", Site("202012345"));
        await ConnectAsync(http, "Meta");
        Assert.True((await http.GetFromJsonAsync<JsonElement>("/api/social/settings")).GetProperty("photosAvailable").GetBoolean());

        // Gerar: a IA sugere a cena e a Vitta usa a primeira foto.
        await http.PutAsJsonAsync("/api/social/settings", Settings());
        var ids = (await (await http.PostAsJsonAsync("/api/social/posts/generate", new { days = 2 })).Content.ReadFromJsonAsync<Guid[]>())!;
        var generated = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{ids[0]}");
        Assert.True(generated.GetProperty("hasPhoto").GetBoolean());
        Assert.Equal("family park", generated.GetProperty("photoQuery").GetString());
        Assert.Equal("Fotógrafo 1", generated.GetProperty("photoCredit").GetString());

        // Opcoes no editor: a busca da IA (em ingles) ou uma busca livre (em portugues).
        var options = await http.GetFromJsonAsync<JsonElement>($"/api/social/photos?postId={ids[0]}");
        Assert.Equal("family park", options.GetProperty("query").GetString());
        Assert.Equal(6, options.GetProperty("photos").GetArrayLength());
        Assert.Null(_api.Photos.LastLocale);
        await http.GetFromJsonAsync<JsonElement>("/api/social/photos?q=fam%C3%ADlia&page=2");
        Assert.Equal(("família", 2, "pt-BR"), (_api.Photos.LastQuery, _api.Photos.LastPage, _api.Photos.LastLocale));

        // Post aprovado: trocar a foto volta para rascunho.
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow.AddDays(1), ["Instagram"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.False((await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}")).GetProperty("hasPhoto").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync($"/api/social/posts/{id}/photo", new { photoRef = "pexels:5" })).StatusCode);
        var withPhoto = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal("Draft", withPhoto.GetProperty("status").GetString());
        Assert.Equal("Fotógrafo 5", withPhoto.GetProperty("photoCredit").GetString());
        Assert.Equal(2, withPhoto.GetProperty("artVersion").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"/api/social/posts/{id}/art/Feed")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/social/art/preview", new { headline = "Teste", postId = id })).StatusCode);

        // Aprovar grava a arte com a foto.
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);
        await http.PostAsync($"/api/social/posts/{id}/unapprove", null);

        Assert.Equal(HttpStatusCode.NotFound, (await http.PutAsJsonAsync($"/api/social/posts/{id}/photo", new { photoRef = "pexels:404" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/social/posts/{id}/photo")).StatusCode);
        Assert.False((await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}")).GetProperty("hasPhoto").GetBoolean());

        // Outra corretora nao mexe na foto.
        var (_, other) = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/social/posts/{id}/photo", new { photoRef = "pexels:5" })).StatusCode);
    }

    [Fact]
    public async Task Photos_OffInSettings_OrWithoutServerKey()
    {
        var (_, http) = await NewTenantAsync();
        await http.PutAsJsonAsync("/api/social/settings", Settings(usePhotos: false));
        Assert.False((await http.GetFromJsonAsync<JsonElement>("/api/social/settings")).GetProperty("usePhotos").GetBoolean());
        var ids = (await (await http.PostAsJsonAsync("/api/social/posts/generate", new { days = 3 })).Content.ReadFromJsonAsync<Guid[]>())!;
        Assert.False((await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{ids[0]}")).GetProperty("hasPhoto").GetBoolean());

        _api.Photos.Enabled = false;
        try
        {
            Assert.False((await http.GetFromJsonAsync<JsonElement>("/api/social/settings")).GetProperty("photosAvailable").GetBoolean());
            var options = await http.GetFromJsonAsync<JsonElement>($"/api/social/photos?postId={ids[0]}");
            Assert.False(options.GetProperty("enabled").GetBoolean());
            var set = await http.PutAsJsonAsync($"/api/social/posts/{ids[0]}/photo", new { photoRef = "pexels:1" });
            Assert.Equal(HttpStatusCode.BadRequest, set.StatusCode);
            Assert.Contains("PEXELS_API_KEY", await set.Content.ReadAsStringAsync());
        }
        finally
        {
            _api.Photos.Enabled = true;
        }
    }

    [Fact]
    public async Task WhatsApp_PostWithoutConnectedAccounts_ApprovesAndIsMarkedSent()
    {
        var (_, http) = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/settings/site", Site("202012345"))).StatusCode);
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow.AddMinutes(5), ["WhatsApp"]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync($"/api/social/posts/{id}/whatsapp-sent", null)).StatusCode); // rascunho
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"/api/social/posts/{id}/art/Feed")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/whatsapp-sent", null)).StatusCode);

        var post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal("Published", post.GetProperty("status").GetString());
        Assert.Equal("Published", post.GetProperty("targets")[0].GetProperty("status").GetString());
        Assert.True(post.GetProperty("canReopen").GetBoolean());

        // Duplicar: rascunho novo com o mesmo texto.
        var dup = await http.PostAsync($"/api/social/posts/{id}/duplicate", null);
        Assert.Equal(HttpStatusCode.Created, dup.StatusCode);
        var copyId = (await dup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var copy = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{copyId}");
        Assert.Equal("Draft", copy.GetProperty("status").GetString());
        Assert.Equal(post.GetProperty("caption").GetString(), copy.GetProperty("caption").GetString());

        // Envio de teste: reabrir zera o envio e volta a rascunho.
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/reopen", null)).StatusCode);
        post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal("Draft", post.GetProperty("status").GetString());
        Assert.Equal("Pending", post.GetProperty("targets")[0].GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync($"/api/social/posts/{id}/reopen", null)).StatusCode);
    }

    [Fact]
    public async Task Generate_CreatesSpecialDatePost_OnlyOnce()
    {
        var (_, http) = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/social/settings", Settings())).StatusCode);
        var newYear = new DateOnly(DateTime.UtcNow.Year + 1, 1, 1);

        var res = await http.PostAsJsonAsync("/api/social/posts/generate", new { from = newYear, days = 1 });
        var id = Assert.Single((await res.Content.ReadFromJsonAsync<Guid[]>())!);
        Assert.Equal("SpecialDate", Assert.Single(_api.Ai.LastRequest!.Slots).TopicKind);
        var post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal("SpecialDate", post.GetProperty("topicKind").GetString());
        Assert.Equal("Ano Novo", post.GetProperty("topicLabel").GetString());

        var again = await http.PostAsJsonAsync("/api/social/posts/generate", new { from = newYear, days = 1 });
        Assert.Empty((await again.Content.ReadFromJsonAsync<Guid[]>())!);
    }

    [Fact]
    public async Task EditPost_AddingAChannel_SavesTheNewTarget()
    {
        // Regressao: o alvo novo era gravado como UPDATE (0 linhas) e dava "Erro inesperado" no Postgres.
        var (_, http) = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/settings/site", Site("202012345"))).StatusCode);
        var when = DateTimeOffset.UtcNow.AddMinutes(5);
        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(when, ["Instagram"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync($"/api/social/posts/{id}", ManualPost(when, ["Instagram", "WhatsApp"]))).StatusCode);
        var post = await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}");
        Assert.Equal(2, post.GetProperty("targets").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync($"/api/social/posts/{id}", ManualPost(when, ["WhatsApp"]))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task WhatsApp_BirthdayAgenda_Card_Sent_AndOptOut()
    {
        var (_, http) = await NewTenantAsync();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);
        var day = new DateOnly(today.Year, today.Month, Math.Min(today.Day, 28));
        var birth = new DateOnly(1985, day.Month, day.Day);
        var res = await http.PostAsJsonAsync("/api/clients", new { fullName = "MARIA da Silva", cpf = "529.982.247-25", birthDate = birth, phone = "(21) 98888-7777" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var clientId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var from = day.AddDays(-3).ToString("yyyy-MM-dd");
        var to = day.AddDays(3).ToString("yyyy-MM-dd");

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/social/whatsapp/message", new { message = "Parabéns, {nome}! {idade} anos. {corretora}" })).StatusCode);
        var agenda = await http.GetFromJsonAsync<JsonElement>($"/api/social/whatsapp/agenda?from={from}&to={to}");
        var b = Assert.Single(agenda.GetProperty("birthdays").EnumerateArray());
        Assert.Equal("Maria", b.GetProperty("firstName").GetString());
        Assert.Equal("5521988887777", b.GetProperty("phone").GetString());
        Assert.Equal($"Parabéns, Maria! {day.Year - 1985} anos. Corretora", b.GetProperty("text").GetString()![..$"Parabéns, Maria! {day.Year - 1985} anos. Corretora".Length]);
        Assert.Equal(JsonValueKind.Null, b.GetProperty("sentAt").ValueKind);

        Assert.Equal(1, b.GetProperty("texts").GetArrayLength()); // mensagem propria: uma so
        Assert.True(agenda.GetProperty("photosEnabled").GetBoolean());

        var card = await http.GetAsync($"/api/social/whatsapp/birthdays/{clientId}/card");
        Assert.Equal("image/png", card.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"/api/social/whatsapp/birthdays/{clientId}/card?shuffle=3")).StatusCode);

        // Sem mensagem propria: as variacoes do Vitta, a escolhida primeiro.
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/social/whatsapp/message", new { message = "" })).StatusCode);
        var variations = (await http.GetFromJsonAsync<JsonElement>($"/api/social/whatsapp/agenda?from={from}&to={to}")).GetProperty("birthdays")[0];
        var texts = variations.GetProperty("texts").EnumerateArray().Select(t => t.GetString()).ToList();
        Assert.Equal(6, texts.Distinct().Count());
        Assert.Equal(variations.GetProperty("text").GetString(), texts[0]);
        Assert.All(texts, t => Assert.Contains("Maria", t));
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/social/whatsapp/message", new { message = "Parabéns, {nome}! {idade} anos. {corretora}" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/whatsapp/birthdays/{clientId}/sent", new { year = day.Year })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/whatsapp/birthdays/{clientId}/sent", new { year = day.Year })).StatusCode); // nao duplica
        agenda = await http.GetFromJsonAsync<JsonElement>($"/api/social/whatsapp/agenda?from={from}&to={to}");
        Assert.NotEqual(JsonValueKind.Null, agenda.GetProperty("birthdays")[0].GetProperty("sentAt").ValueKind);
        var history = await http.GetFromJsonAsync<JsonElement>($"/api/contacts?clientId={clientId}");
        Assert.Equal(1, history.EnumerateArray().Count(h => h.GetProperty("summary").GetString()!.Contains("aniversário")));

        // Envio de teste: desfazer volta a pendente.
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/social/whatsapp/birthdays/{clientId}/sent?year={day.Year}")).StatusCode);
        agenda = await http.GetFromJsonAsync<JsonElement>($"/api/social/whatsapp/agenda?from={from}&to={to}");
        Assert.Equal(JsonValueKind.Null, agenda.GetProperty("birthdays")[0].GetProperty("sentAt").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/whatsapp/birthdays/{clientId}/sent", new { year = day.Year })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync($"/api/social/whatsapp/clients/{clientId}/messages", new { accepts = false })).StatusCode);
        agenda = await http.GetFromJsonAsync<JsonElement>($"/api/social/whatsapp/agenda?from={from}&to={to}");
        Assert.False(agenda.GetProperty("birthdays")[0].GetProperty("acceptsMessages").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"/api/social/whatsapp/birthdays/{clientId}/sent", new { year = day.Year + 1 })).StatusCode);
    }

    [Fact]
    public async Task CalendarFeed_IsSecretPerUser_RespectsOptOut_AndCanBeRevoked()
    {
        var (_, http) = await NewTenantAsync();
        var (_, other) = await NewTenantAsync();
        async Task<Guid> Add(HttpClient c, string name, string cpf, string birth) =>
            (await (await c.PostAsJsonAsync("/api/clients", new { fullName = name, cpf, birthDate = birth })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var ana = await Add(http, "ANA Souza Sigilosa", "529.982.247-25", "1984-02-29");
        var bia = await Add(http, "Beatriz Lima", "111.444.777-35", "1990-06-10");
        await Add(other, "Carlos Outro", "529.982.247-25", "1970-06-10");
        await http.PutAsJsonAsync($"/api/social/whatsapp/clients/{bia}/messages", new { accepts = false });

        Assert.Equal(JsonValueKind.Null, (await http.GetFromJsonAsync<JsonElement>("/api/social/calendar")).GetProperty("path").ValueKind);
        async Task<string> Create() =>
            (await (await http.PostAsync("/api/social/calendar", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;
        var path = await Create();
        Assert.Equal(path, (await http.GetFromJsonAsync<JsonElement>("/api/social/calendar")).GetProperty("path").GetString());

        var res = await Client().GetAsync(path); // sem login
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("text/calendar", res.Content.Headers.ContentType!.MediaType);
        var ics = (await res.Content.ReadAsStringAsync()).Replace("\r\n ", string.Empty);
        Assert.Contains("Ana faz", ics);
        Assert.Contains($"https://vitta.test/clientes/{ana}", ics);
        Assert.Contains("SUMMARY:Natal", ics);
        Assert.DoesNotContain("Sigilosa", ics); // so o primeiro nome
        Assert.DoesNotContain("Beatriz", ics); // pediu para nao receber mensagens
        Assert.DoesNotContain("Carlos", ics); // outra corretora

        var renewed = await Create();
        Assert.NotEqual(path, renewed);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client().GetAsync(renewed)).StatusCode);

        // Usuario desativado: o endereco dele para junto com o acesso.
        var mail = $"corretor-{Guid.NewGuid():N}@x.test";
        var created = await http.PostAsJsonAsync("/api/users", new { name = "Corretor", email = mail, role = "Broker", temporaryPassword = Password });
        var userId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var brokerPath = (await (await Client(await LoginAsync(mail)).PostAsync("/api/social/calendar", null)).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("path").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await Client().GetAsync(brokerPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/users/{userId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(brokerPath)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await http.DeleteAsync("/api/social/calendar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(renewed)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/api/public/calendar/qualquer.ics")).StatusCode);
    }

    [Fact]
    public async Task WhatsApp_Birthday_AiText_AndChosenPhoto()
    {
        var (_, http) = await NewTenantAsync();
        var res = await http.PostAsJsonAsync("/api/clients", new { fullName = "MARIA da Silva", cpf = "529.982.247-25", birthDate = "1985-03-10", phone = "(21) 98888-7777" });
        var clientId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var url = $"/api/social/whatsapp/birthdays/{clientId}";

        // Texto novo da IA: o nome so entra aqui, nunca no pedido.
        var written = await http.PostAsJsonAsync($"{url}/text", new { instruction = "mais curta", avoid = new[] { "Viva, {nome}!" } });
        Assert.Equal(HttpStatusCode.OK, written.StatusCode);
        var dto = await written.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Que alegria, Maria! Um abraço da Corretora", dto.GetProperty("text").GetString()![..42]);
        Assert.Contains("{nome}", dto.GetProperty("template").GetString());
        Assert.Equal("mais curta", _api.Ai.LastBirthday!.Instruction);
        Assert.Contains("Viva, {nome}!", _api.Ai.LastBirthday.Avoid);
        Assert.DoesNotContain("maria", JsonSerializer.Serialize(_api.Ai.LastBirthday), StringComparison.OrdinalIgnoreCase);

        _api.Ai.Offline = true;
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"{url}/text", new { })).StatusCode);
        }
        finally
        {
            _api.Ai.Offline = false;
        }

        // Foto escolhida, sem foto, e foto que nao existe.
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"{url}/card?photo=pexels:5")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"{url}/card?photo=none")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"{url}/card?photo=pexels:404")).StatusCode);

        // Outra corretora nao ve o cliente; quem nao quer mensagens nao ganha texto.
        var (_, other) = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"{url}/text", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{url}/card?photo=pexels:5")).StatusCode);
        await http.PutAsJsonAsync($"/api/social/whatsapp/clients/{clientId}/messages", new { accepts = false });
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"{url}/text", new { })).StatusCode);
    }

    [Fact]
    public async Task WhatsApp_Queue_SendsOnePerPhone_KeepsProgress_AndPublicPage()
    {
        var (_, http) = await NewTenantAsync();
        await http.PutAsJsonAsync("/api/settings/site", Site("202012345"));
        async Task<Guid> NewClient(string fullName, string cpf, string? phone)
        {
            var r = await http.PostAsJsonAsync("/api/clients", new { fullName, cpf, phone });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        var ana = await NewClient("ANA Souza", "529.982.247-25", "(21) 98888-7777");
        var beto = await NewClient("Beto Lima", "111.444.777-35", "(21) 97777-6666");
        await NewClient("Zeca Souza", "123.456.789-09", "21 98888-7777"); // mesmo celular da Ana
        await NewClient("Caio Sem Fone", "987.654.321-00", null);

        var created = await http.PostAsJsonAsync("/api/social/posts", ManualPost(DateTimeOffset.UtcNow.AddMinutes(5), ["WhatsApp"]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var page = new Uri(PublicPostLink.For("https://vitta.test", id)!).AbsolutePath;
        Assert.Equal(HttpStatusCode.Conflict, (await http.GetAsync($"/api/social/posts/{id}/queue")).StatusCode); // rascunho
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(page)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);

        async Task<JsonElement> Queue() => await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}/queue");
        var q = await Queue();
        var clients = q.GetProperty("clients").EnumerateArray().ToList();
        Assert.Equal([ana, beto], clients.Select(c => c.GetProperty("clientId").GetGuid()));
        Assert.Equal("5521988887777", clients[0].GetProperty("phone").GetString());
        Assert.Contains("Ana", clients[0].GetProperty("greeting").GetString());
        Assert.Equal(1, q.GetProperty("samePhone").GetInt32());
        Assert.Equal(1, q.GetProperty("withoutPhone").GetInt32());
        Assert.StartsWith($"https://vitta.test{page}?a={PublicPostLink.Design}.1\n\n", q.GetProperty("body").GetString());

        // Confirmar duas vezes conta uma; pular nao conta como envio.
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/posts/{id}/queue/{ana}", new { skipped = false })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/posts/{id}/queue/{beto}", new { skipped = true })).StatusCode);
        q = await Queue();
        Assert.Equal(1, q.GetProperty("sentToday").GetInt32());
        Assert.Equal(["Sent", "Skipped"], q.GetProperty("clients").EnumerateArray().Select(c => c.GetProperty("status").GetString()));
        var history = await http.GetFromJsonAsync<JsonElement>($"/api/contacts?clientId={ana}");
        Assert.Equal(1, history.EnumerateArray().Count(h => h.GetProperty("summary").GetString()!.Contains("enviado pelo WhatsApp")));

        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/social/posts/{id}/queue/{beto}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync($"/api/social/whatsapp/clients/{beto}/messages", new { accepts = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"/api/social/posts/{id}/queue/{beto}", new { skipped = false })).StatusCode);
        Assert.Equal(1, (await Queue()).GetProperty("optedOut").GetInt32());

        // Prospects: so com a caixa marcada; telefone que ja e de cliente nao repete e o perdido fica fora.
        async Task<Guid> NewProspect(string name, string phone)
        {
            var r = await http.PostAsJsonAsync("/api/prospects", new { name, phone });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        var duda = await NewProspect("Duda Reis", "(21) 96666-5555");
        await NewProspect("Ana de Novo", "(21) 98888-7777");
        var lost = await NewProspect("Perdido Silva", "(21) 95555-4444");
        await http.PostAsJsonAsync($"/api/prospects/{lost}/stage", new { stage = "Lost" });
        q = await Queue();
        Assert.Equal(1, q.GetProperty("prospectCount").GetInt32());
        Assert.DoesNotContain(q.GetProperty("clients").EnumerateArray(), c => c.GetProperty("isProspect").GetBoolean());
        async Task<List<JsonElement>> Prospects() => (await http.GetFromJsonAsync<JsonElement>($"/api/social/posts/{id}/queue?prospects=true"))
            .GetProperty("clients").EnumerateArray().Where(c => c.GetProperty("isProspect").GetBoolean()).ToList();
        Assert.Equal(duda, Assert.Single(await Prospects()).GetProperty("clientId").GetGuid());
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"/api/social/posts/{id}/queue/{duda}", new { skipped = false })).StatusCode);
        Assert.Equal("Sent", Assert.Single(await Prospects()).GetProperty("status").GetString());
        var prospectHistory = await http.GetFromJsonAsync<JsonElement>($"/api/contacts?prospectId={duda}");
        Assert.Contains(prospectHistory.EnumerateArray(), h => h.GetProperty("summary").GetString()!.Contains("enviado pelo WhatsApp"));

        // Pediu para nao receber: sai da fila e, ao virar cliente, continua valendo (o envio feito tambem acompanha).
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync($"/api/prospects/{duda}/messages", new { accepts = false })).StatusCode);
        Assert.Empty(await Prospects());
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"/api/social/posts/{id}/queue/{duda}", new { skipped = false })).StatusCode);
        var converted = await http.PostAsJsonAsync($"/api/prospects/{duda}/convert", new { cpf = "390.533.447-05" });
        Assert.Equal(HttpStatusCode.Created, converted.StatusCode);
        var dudaClient = (await converted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("clientId").GetGuid();
        Assert.Equal(2, (await Queue()).GetProperty("optedOut").GetInt32());
        await http.PutAsJsonAsync($"/api/social/whatsapp/clients/{dudaClient}/messages", new { accepts = true });
        Assert.Equal("Sent", (await Queue()).GetProperty("clients").EnumerateArray()
            .Single(c => c.GetProperty("clientId").GetGuid() == dudaClient).GetProperty("status").GetString());

        // Outra corretora nao ve a fila.
        var (_, other) = await NewTenantAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/social/posts/{id}/queue")).StatusCode);

        // Pagina publica, sem login: etiquetas da miniatura, SUSEP e arte leve.
        var html = await Client().GetStringAsync(page);
        Assert.Contains("property=\"og:title\"", html);
        Assert.Contains($"{page}/arte.jpg?v=1.{PublicPostLink.Design}", html);
        Assert.Contains("202012345", html);
        var jpg = await Client().GetAsync($"{page}/arte.jpg");
        Assert.Equal("image/jpeg", jpg.Content.Headers.ContentType!.MediaType);
        Assert.InRange((await jpg.Content.ReadAsByteArrayAsync()).Length, 1_000, 300_000);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/api/public/p/invalido")).StatusCode);

        // Reabrir (envio de teste) zera a fila.
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/whatsapp-sent", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/reopen", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync($"/api/social/posts/{id}/approve", null)).StatusCode);
        Assert.Equal(0, (await Queue()).GetProperty("sentToday").GetInt32());
    }

    /// <summary>Banco de fotos falso: "pexels:N" e do "Fotógrafo N"; "pexels:404" nao existe.</summary>
    public sealed class FakeStockPhotos : IStockPhotoService
    {
        // PNG 1x1.
        private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        public bool Enabled { get; set; } = true;
        public bool IsEnabled => Enabled;
        public string? ProviderName => Enabled ? "Pexels" : null;
        public string? LastQuery { get; private set; }
        public int LastPage { get; private set; }
        public string? LastLocale { get; private set; }

        private static StockPhoto Photo(int n) => new($"pexels:{n}", $"https://images.pexels.com/{n}-thumb.jpg", $"Fotógrafo {n}", null,
            $"https://www.pexels.com/photo/{n}/", null, 1600, 1067);

        public Task<IReadOnlyList<StockPhoto>> SearchAsync(string query, int page, int perPage, string? locale, CancellationToken ct = default)
        {
            (LastQuery, LastPage, LastLocale) = (query, page, locale);
            return Task.FromResult<IReadOnlyList<StockPhoto>>(Enumerable.Range(1, perPage).Select(Photo).ToList());
        }

        public Task<StockPhotoFile?> DownloadAsync(string photoRef, CancellationToken ct = default) =>
            Task.FromResult(photoRef == "pexels:404" || !photoRef.StartsWith("pexels:", StringComparison.Ordinal)
                ? null
                : new StockPhotoFile(Photo(int.Parse(photoRef[7..], System.Globalization.CultureInfo.InvariantCulture)), Png));
    }

    /// <summary>IA falsa: um post por espaco do calendario.</summary>
    public sealed class FakeSocialAi : IAiService
    {
        public bool Offline { get; set; }
        public SocialPostsRequest? LastRequest { get; private set; }

        public Task<PortfolioAnalysisResult> AnalyzePortfolioAsync(PortfolioAnalysisRequest request, CancellationToken cancellationToken = default) =>
            throw new AiUnavailableException("offline");
        public SocialRewriteRequest? LastRewrite { get; private set; }

        public Task<SocialPostsResult> GenerateSocialPostsAsync(SocialPostsRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            if (Offline)
            {
                throw new AiUnavailableException("offline");
            }

            var posts = request.Slots.Select(s => new SocialAiPost($"Post sobre {s.TopicLabel}", "Subtítulo", $"Legenda sobre {s.TopicLabel}.",
                "Resumo Google", ["#vida"], [], "family park")).ToList();
            return Task.FromResult(new SocialPostsResult(posts, "fake/model"));
        }

        public BirthdayMessageRequest? LastBirthday { get; private set; }

        public Task<BirthdayMessageResult> WriteBirthdayMessageAsync(BirthdayMessageRequest request, CancellationToken cancellationToken = default)
        {
            LastBirthday = request;
            return Offline
                ? throw new AiUnavailableException("offline")
                : Task.FromResult(new BirthdayMessageResult("Que alegria, {nome}! Um abraço da {corretora}.", "fake/model"));
        }

        public Task<SocialRewriteResult> RewriteSocialPostAsync(SocialRewriteRequest request, CancellationToken cancellationToken = default)
        {
            LastRewrite = request;
            return Offline
                ? throw new AiUnavailableException("offline")
                : Task.FromResult(new SocialRewriteResult(new SocialAiPost("Título refeito", null, "Legenda refeita", null, [], []), "fake/model"));
        }

        public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default) => Task.FromResult(!Offline);
        public Task<string> SummarizePortfolioChangesAsync(string insurerName, DateOnly referenceMonth, IReadOnlyList<string> changes, CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);
        public Task<SpreadsheetSuggestion> AnalyzeSpreadsheetAsync(SpreadsheetAnalysisRequest request, CancellationToken cancellationToken = default) =>
            throw new AiUnavailableException("offline");
        public Task<AiProvidersInfo> GetProvidersAsync(CancellationToken cancellationToken = default) => throw new AiUnavailableException("offline");
        public Task<AiConnectionTest> TestConnectionAsync(LlmChoice choice, CancellationToken cancellationToken = default) =>
            throw new AiUnavailableException("offline");
    }
}
