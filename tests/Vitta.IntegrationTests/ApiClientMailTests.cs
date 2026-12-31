using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Notifications;
using Vitta.Domain.Common;

namespace Vitta.IntegrationTests;

/// <summary>E-mails automaticos aos clientes (#17): quem recebe, nunca duas vezes, falhas e descadastro.</summary>
public sealed class ApiClientMailTests : IClassFixture<ApiSocialTests.Api>
{
    private const string Password = "Senha@forte1";
    private readonly FakeMail _mail = new();
    private readonly WebApplicationFactory<Program> _api;

    public ApiClientMailTests(ApiSocialTests.Api api) =>
        _api = api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(_mail)));

    private sealed class FakeMail : IEmailSender
    {
        public bool IsConfigured => true;
        public string? From => "vitta@exemplo.test";
        public string? AppUrl => "https://vitta.test";
        public EmailServerInfo Server => new("smtp", 587, "u", From, "Vitta", true);
        public List<EmailMessage> Sent { get; } = [];
        public Func<EmailMessage, EmailSendException?> Fail { get; set; } = _ => null;

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (Fail(message) is { } ex)
            {
                throw ex;
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Horario de Brasilia (UTC-3).</summary>
    private static DateTimeOffset Brazil(int y, int m, int d, int h) => new(y, m, d, h, 0, 0, TimeSpan.FromHours(-3));

    private HttpClient Client(string? token = null)
    {
        var http = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://vitta.test"), AllowAutoRedirect = false });
        if (token is not null)
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http;
    }

    private async Task<string> LoginAsync(string email) =>
        (await (await Client().PostAsJsonAsync("/api/auth/login", new { email, password = Password })).Content.ReadFromJsonAsync<JsonElement>())
        .GetProperty("accessToken").GetString()!;

    private async Task<(Guid Id, HttpClient Http)> NewTenantAsync(bool birthday = true, bool christmas = true, bool newYear = true)
    {
        var slug = "mail-" + Guid.NewGuid().ToString("N")[..8];
        var res = await Client(await LoginAsync("equipe@vitta.test")).PostAsJsonAsync("/api/platform/tenants",
            new { name = "Corretora " + slug, slug, adminName = "Admin", adminEmail = $"admin@{slug}.test", adminPassword = Password, plan = "Large" });
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var http = Client(await LoginAsync($"admin@{slug}.test"));
        Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsJsonAsync("/api/settings/client-mails", new
        {
            birthdayEnabled = birthday, christmasEnabled = christmas, newYearEnabled = newYear, christmasMessage = "Feliz Natal, {nome}! <b>{corretora}</b>",
            newYearMessage = (string?)null, sendAt = "09:00",
        })).StatusCode);
        return (id, http);
    }

    private static async Task<Guid> AddAsync(HttpClient http, string name, string cpf, string? email, string birth)
    {
        var res = await http.PostAsJsonAsync("/api/clients", new { fullName = name, cpf, email, birthDate = birth });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<Result<int>> RunAsync(Guid tenantId, DateTimeOffset now)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
        return await ActivatorUtilities.CreateInstance<SendDueClientMailsHandler>(scope.ServiceProvider, new At(now))
            .Handle(new SendDueClientMailsCommand(), default);
    }

    [Fact]
    public async Task Birthday_GoesOncePerYear_OnlyToWhoCanReceive_AndShowsInAgenda()
    {
        var (id, http) = await NewTenantAsync();
        var (_, other) = await NewTenantAsync();
        var ana = await AddAsync(http, "ANA Souza", "529.982.247-25", "ana@x.test", "1984-05-10");
        var optedOut = await AddAsync(http, "Bia Lima", "111.444.777-35", "bia@x.test", "1984-05-10");
        await http.PutAsJsonAsync($"/api/social/whatsapp/clients/{optedOut}/messages", new { accepts = false });
        await AddAsync(http, "Caio Sem Email", "123.456.789-09", null, "1984-05-10");
        var greeted = await AddAsync(http, "Davi Zap", "935.411.347-80", "davi@x.test", "1984-05-10");
        var year = DateTime.UtcNow.Year;
        await http.PostAsJsonAsync($"/api/social/whatsapp/birthdays/{greeted}/sent", new { year });
        await AddAsync(http, "Eva Outro Dia", "390.533.447-05", "eva@x.test", "1984-05-11");
        await AddAsync(other, "Fabio Outra Corretora", "529.982.247-25", "fabio@x.test", "1984-05-10");

        Assert.Equal(0, (await RunAsync(id, Brazil(year, 5, 10, 8))).Value); // antes da hora
        Assert.Equal(1, (await RunAsync(id, Brazil(year, 5, 10, 9))).Value);
        Assert.Equal(0, (await RunAsync(id, Brazil(year, 5, 10, 10))).Value); // nunca repete

        var mail = Assert.Single(_mail.Sent);
        Assert.Equal(["ana@x.test"], mail.To);
        Assert.Equal("Feliz aniversário, Ana!", mail.Subject);
        Assert.StartsWith("Corretora mail-", mail.FromName);
        Assert.Contains(mail.UnsubscribeUrl!, mail.Text);

        var agenda = await http.GetFromJsonAsync<JsonElement>($"/api/social/whatsapp/agenda?from={year}-05-10&to={year}-05-10");
        var channels = agenda.GetProperty("birthdays").EnumerateArray().ToDictionary(b => b.GetProperty("clientId").GetGuid(), b => b.GetProperty("sentChannel").GetString());
        Assert.Equal("Email", channels[ana]);
        Assert.Equal("WhatsApp", channels[greeted]);
        var history = await http.GetFromJsonAsync<JsonElement>($"/api/contacts?clientId={ana}");
        Assert.Contains(history.EnumerateArray(), h => h.GetProperty("summary").GetString()!.Contains("aniversário"));
    }

    [Fact]
    public async Task Deceased_NeverReceives_NorAppearsInAgenda()
    {
        var (id, http) = await NewTenantAsync();
        var client = await AddAsync(http, "Gil Saudade", "529.982.247-25", "gil@x.test", "1950-05-10");
        var res = await http.PostAsJsonAsync("/api/portfolio/occurrences", new { clientId = client, occurrence = new { category = "Death", referenceMonth = "2026-04-01" } });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());

        Assert.Equal(0, (await RunAsync(id, Brazil(2027, 5, 10, 9))).Value);
        Assert.Equal(0, (await RunAsync(id, Brazil(2027, 12, 24, 9))).Value);
        var agenda = await http.GetFromJsonAsync<JsonElement>("/api/social/whatsapp/agenda?from=2027-05-10&to=2027-05-10");
        Assert.Empty(agenda.GetProperty("birthdays").EnumerateArray());
    }

    [Fact]
    public async Task Holidays_InBatches_EscapeHtml_AndRespectSwitches()
    {
        var (id, http) = await NewTenantAsync(birthday: false, newYear: false);
        var cpfs = new[] { "529.982.247-25", "111.444.777-35", "123.456.789-09" };
        for (var i = 0; i < cpfs.Length; i++)
        {
            await AddAsync(http, $"Cliente{i} Teste", cpfs[i], $"c{i}@x.test", "1980-02-02");
        }

        Assert.Equal(3, (await RunAsync(id, Brazil(2027, 12, 24, 9))).Value);
        Assert.Equal(0, (await RunAsync(id, Brazil(2027, 12, 25, 9))).Value); // ja receberam na vespera
        Assert.Equal(0, (await RunAsync(id, Brazil(2027, 12, 31, 9))).Value); // Ano Novo desligado
        Assert.All(_mail.Sent, m => Assert.Contains("&lt;b&gt;Corretora", m.Html));
        Assert.Equal(3, (await RunAsync(id, Brazil(2028, 12, 24, 9))).Value); // no ano seguinte, de novo
    }

    [Fact]
    public async Task ServerFailure_RetriesLater_ButRejectedAddressDoesNot()
    {
        var (id, http) = await NewTenantAsync();
        await AddAsync(http, "Ana Souza", "529.982.247-25", "ana@x.test", "1984-05-10");
        await AddAsync(http, "Zeca Errado", "111.444.777-35", "nao-existe@x.test", "1984-05-10");

        _mail.Fail = _ => new EmailSendException("servidor fora");
        Assert.True((await RunAsync(id, Brazil(2027, 5, 10, 9))).IsFailure);

        _mail.Fail = m => m.To[0].StartsWith("nao-existe") ? new EmailSendException("550 no such user") { RecipientRejected = true } : null;
        Assert.Equal(1, (await RunAsync(id, Brazil(2027, 5, 10, 10))).Value);
        _mail.Fail = _ => null;
        Assert.Equal(0, (await RunAsync(id, Brazil(2027, 5, 10, 11))).Value);
        Assert.Equal("ana@x.test", Assert.Single(_mail.Sent).To[0]);
    }

    [Fact]
    public async Task Unsubscribe_OpeningDoesNothing_ConfirmingStopsEverything()
    {
        var (id, http) = await NewTenantAsync();
        await AddAsync(http, "Ana Souza", "529.982.247-25", "ana@x.test", "1984-05-10");
        Assert.Equal(1, (await RunAsync(id, Brazil(2027, 5, 10, 9))).Value);
        var path = new Uri(Assert.Single(_mail.Sent).UnsubscribeUrl!).PathAndQuery;

        var page = await Client().GetAsync(path); // sem login
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("<form", await page.Content.ReadAsStringAsync());
        async Task<bool> Accepts() => (await http.GetFromJsonAsync<JsonElement>("/api/social/whatsapp/agenda?from=2027-05-10&to=2027-05-10"))
            .GetProperty("birthdays")[0].GetProperty("acceptsMessages").GetBoolean();
        Assert.True(await Accepts());

        // Como o Gmail faz no "Cancelar inscricao".
        var done = await Client().PostAsync(path, new FormUrlEncodedContent([new("List-Unsubscribe", "One-Click")]));
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Contains("Pronto", await done.Content.ReadAsStringAsync());
        Assert.False(await Accepts());
        Assert.Equal(0, (await RunAsync(id, Brazil(2027, 12, 24, 9))).Value);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().PostAsync("/api/public/mensagens/AAAAAAAAAAAAAAAAAAAAAA/sair", null)).StatusCode);
    }

    [Fact]
    public async Task Settings_DefaultOff_TestGoesOnlyToWhoAsked()
    {
        var (_, http) = await NewTenantAsync(false, false, false);
        await AddAsync(http, "Ana Souza", "529.982.247-25", "ana@x.test", "1984-05-10");
        var s = await http.GetFromJsonAsync<JsonElement>("/api/settings/client-mails");
        Assert.True(s.GetProperty("ready").GetBoolean());
        Assert.Equal(1, s.GetProperty("clientsWithEmail").GetInt32());

        Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/settings/client-mails/test", new { occasion = "Christmas" })).StatusCode);
        var mail = Assert.Single(_mail.Sent);
        Assert.StartsWith("admin@", mail.To[0]);
        Assert.StartsWith("[Teste]", mail.Subject);
        Assert.Null(mail.UnsubscribeUrl);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync("/api/settings/client-mails",
            new { birthdayEnabled = true, christmasEnabled = false, newYearEnabled = false, sendAt = "03:00" })).StatusCode);
    }
}
