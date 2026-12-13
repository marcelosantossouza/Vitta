using Microsoft.Extensions.Logging.Abstractions;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Imports;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Imports;
using Vitta.Domain.Platform;
using Vitta.Domain.Settings;
using Vitta.Domain.Tenants;

namespace Vitta.Application.UnitTests;

/// <summary>IA da plataforma (#11): padrao da Vitta, excecao por corretora e modulos por corretora.</summary>
public class AiSettingsTests
{
    private static readonly Tenant Broker = Tenant.Create("Corretora Teste", "corretora-teste").Value;

    [Fact]
    public async Task PlatformDefault_IsSaved_AndAudited()
    {
        var platform = new FakePlatformSettingsRepository();
        var audit = new FakeAuditRepository();
        var uow = new FakeUnitOfWork();
        var handler = new UpdatePlatformAiHandler(platform, NewAuditLog(audit), uow);

        Assert.True((await handler.Handle(new UpdatePlatformAiCommand(AiProvider.Groq, " openai/gpt-oss-20b ", "LOW"), default)).IsSuccess);
        Assert.Equal((AiProvider.Groq, "openai/gpt-oss-20b", "low"), (platform.Saved!.AiProvider, platform.Saved.AiModel, platform.Saved.AiEffort));
        Assert.Equal("ai.default", Assert.Single(audit.Entries).Action);

        Assert.True((await handler.Handle(new UpdatePlatformAiCommand(null, null, null), default)).IsSuccess);
        Assert.Null(platform.Saved.AiProvider);
    }

    [Theory]
    [InlineData("modelo com espaço", "medium")]
    [InlineData("claude-haiku-5-5", "extreme")]
    public async Task PlatformDefault_RejectsInvalidModelOrEffort(string model, string effort)
    {
        var platform = new FakePlatformSettingsRepository();
        var result = await new UpdatePlatformAiHandler(platform, NewAuditLog(new FakeAuditRepository()), new FakeUnitOfWork())
            .Handle(new UpdatePlatformAiCommand(AiProvider.Anthropic, model, effort), default);

        Assert.True(result.IsFailure);
        Assert.Null(platform.Saved?.AiProvider);
    }

    [Fact]
    public async Task Resolver_TenantExceptionWins_ThenPlatform_ThenServiceDefault()
    {
        var platform = new FakePlatformSettingsRepository();
        Assert.Null(await new AiChoiceResolver(new FakeAiSettingsRepository(), platform).ResolveAsync());

        var settings = PlatformSettings.CreateDefault();
        settings.SetAi(AiProvider.Anthropic, "claude-haiku-5-5", "medium");
        platform.Add(settings);
        Assert.Equal(new LlmChoice("anthropic", "claude-haiku-5-5", "medium"), await new AiChoiceResolver(new FakeAiSettingsRepository(), platform).ResolveAsync());

        var own = AiSettings.Create(AiProvider.Groq, "openai/gpt-oss-120b", "high").Value;
        Assert.Equal(new LlmChoice("groq", "openai/gpt-oss-120b", "high"), await new AiChoiceResolver(new FakeAiSettingsRepository(own), platform).ResolveAsync());
    }

    [Fact]
    public async Task Analyze_WithModule_SendsResolvedChoiceToAi()
    {
        var own = AiSettings.Create(AiProvider.Groq, "openai/gpt-oss-120b", "high").Value;
        var ai = new FakeAiService(_ => new SpreadsheetSuggestion(1, [new("name", 1)], null, null, "high", "ai"));
        var handler = new AnalyzeSpreadsheetHandler(new FakeSpreadsheetReader(["Nome"], ["Ana"]), ai,
            new AiChoiceResolver(new FakeAiSettingsRepository(own), new FakePlatformSettingsRepository()), Gate(Broker),
            NullLogger<AnalyzeSpreadsheetHandler>.Instance);

        var result = await handler.Handle(new AnalyzeSpreadsheetCommand(ImportTemplateKind.Prospects, "x.csv", Stream.Null, null), default);

        Assert.Equal("ai", result.Value.AnalyzedBy);
        Assert.Equal(new LlmChoice("groq", "openai/gpt-oss-120b", "high"), ai.LastRequest!.Llm);
    }

    [Fact]
    public async Task Analyze_WithoutModule_UsesColumnNames_AndExplains()
    {
        var tenant = Tenant.Create("Sem IA", "sem-ia").Value;
        tenant.SetModules([]);
        var ai = new FakeAiService(_ => throw new InvalidOperationException("nao deveria chamar a IA"));
        var handler = new AnalyzeSpreadsheetHandler(new FakeSpreadsheetReader(["Nome", "Telefone"], ["Ana", "11999990000"]), ai,
            new AiChoiceResolver(new FakeAiSettingsRepository(), new FakePlatformSettingsRepository()), Gate(tenant),
            NullLogger<AnalyzeSpreadsheetHandler>.Instance);

        var result = await handler.Handle(new AnalyzeSpreadsheetCommand(ImportTemplateKind.Prospects, "x.csv", Stream.Null, null), default);

        Assert.Equal("heuristic", result.Value.AnalyzedBy);
        Assert.Contains("Fale com a Vitta", result.Value.Notes);
        Assert.Null(ai.LastRequest);
    }

    [Fact]
    public async Task ModuleGate_TrialHasEverything_SuspendedModulesAreRefusedWithClearError()
    {
        var tenant = Tenant.Create("Corretora X", "corretora-x").Value;
        tenant.SetModules([TenantModule.PortfolioAi]);

        var gate = Gate(tenant);
        Assert.True(await gate.HasAsync(TenantModule.PortfolioAi));
        var refused = await gate.EnsureAsync(TenantModule.SocialAi);
        Assert.Equal(Domain.Common.ErrorType.Forbidden, refused.Error.Type);
        Assert.Contains("Redes sociais com IA", refused.Error.Message);

        tenant.SetStatus(TenantStatus.Trial);
        Assert.True(await gate.HasAsync(TenantModule.SocialAi));
    }

    [Fact]
    public async Task Test_WhenServiceIsDown_ReturnsFriendlyFailure()
    {
        var result = await new TestAiConnectionHandler(new FakeAiService())
            .Handle(new TestAiConnectionCommand(AiProvider.Anthropic, "claude-haiku-5-5", "medium"), default);

        Assert.False(result.Ok);
        Assert.Contains("não respondeu", result.Message);
    }

    private static ModuleGate Gate(Tenant tenant)
    {
        var context = new TenantContext();
        context.Use(tenant.Id);
        return new ModuleGate(context, new SingleTenantRepository(tenant), TimeProvider.System);
    }

    internal static AuditLog NewAuditLog(FakeAuditRepository audit) => new(audit, new FakeActor(), TimeProvider.System);
}

internal sealed class FakePlatformSettingsRepository : IPlatformSettingsRepository
{
    public PlatformSettings? Saved { get; private set; }
    public Task<PlatformSettings?> GetAsync(CancellationToken ct = default) => Task.FromResult(Saved);
    public void Add(PlatformSettings settings) => Saved = settings;
}

internal sealed class FakeAuditRepository : IAuditRepository
{
    public List<AuditEntry> Entries { get; } = [];
    public void Add(AuditEntry entry) => Entries.Add(entry);
    public Task<IReadOnlyList<AuditEntry>> ListAsync(Guid? tenantId, int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AuditEntry>>(Entries.Where(e => tenantId is null || e.TenantId == tenantId).Take(take).ToList());
}

internal sealed class FakeActor : IActorContext
{
    public Guid? UserId { get; } = Guid.NewGuid();
    public string Email => "equipe@vitta.test";
    public bool IsSupport => false;
}

internal sealed class SingleTenantRepository(Tenant tenant) : ITenantRepository
{
    public Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(id == tenant.Id ? tenant : null);
    public Task<Tenant?> GetBySlugAsync(string slug, CancellationToken ct = default) => Task.FromResult(slug == tenant.Slug ? tenant : null);
    public Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TenantSummary>>([new(tenant.Id, tenant.Name, tenant.Slug, tenant.Status, tenant.CreatedAt, 1, null)]);
    public Task<bool> AnyAsync(CancellationToken ct = default) => Task.FromResult(true);
    public void Add(Tenant t) { }
}

/// <summary>Atalhos para os testes que nao tratam de plano: corretora com todos os modulos e biblioteca vazia.</summary>
internal static class TestPlatform
{
    public static AiChoiceResolver Resolver() => new(new FakeAiSettingsRepository(), new FakePlatformSettingsRepository());

    public static ModuleGate AllModules()
    {
        var tenant = Tenant.Create("Corretora", "corretora-testes").Value;
        var context = new TenantContext();
        context.Use(tenant.Id);
        return new ModuleGate(context, new SingleTenantRepository(tenant), TimeProvider.System);
    }

    public static ImportTemplateSource Source(IImportTemplateRepository templates) => new(templates, new EmptyLibrary());

    private sealed class EmptyLibrary : ILibraryTemplateRepository
    {
        public Task<LibraryTemplate?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<LibraryTemplate?>(null);
        public Task<IReadOnlyList<LibraryTemplate>> ListAsync(ImportTemplateKind? kind, bool includeInactive, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LibraryTemplate>>([]);
        public Task<bool> NameExistsAsync(ImportTemplateKind kind, string name, Guid? exceptId, CancellationToken ct = default) => Task.FromResult(false);
        public void Add(LibraryTemplate template) { }
        public void Remove(LibraryTemplate template) { }
    }
}
