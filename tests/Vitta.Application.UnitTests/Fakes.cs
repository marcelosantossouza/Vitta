using Vitta.Domain.Settings;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Imports;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Contacts;
using Vitta.Domain.Imports;
using Vitta.Domain.Prospects;

namespace Vitta.Application.UnitTests;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(++SaveCount);
}

internal sealed class FakeClientRepository : IClientRepository
{
    public List<Client> Clients { get; } = [];
    public HashSet<Guid> WithPolicies { get; } = [];

    public Task<Client?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Clients.FirstOrDefault(c => c.Id == id));
    public Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken ct = default) => Task.FromResult(Clients.Any(c => c.Cpf == cpf));
    public Task<bool> HasPoliciesAsync(Guid clientId, CancellationToken ct = default) => Task.FromResult(WithPolicies.Contains(clientId));
    public Task<IReadOnlyDictionary<string, Guid>> IdsByCpfAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, Guid>>(Clients.ToDictionary(c => c.Cpf.Value, c => c.Id));
    public Task<IReadOnlyList<Client>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Client>>(Clients.Where(c => ids.Contains(c.Id)).ToList());
    public Task<IReadOnlyList<Client>> ListByReferralAsync(Guid referralGroupId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Client>>(Clients.Where(c => c.ReferralGroupId == referralGroupId).ToList());
    public void Add(Client client) => Clients.Add(client);
    public void Remove(Client client) => Clients.Remove(client);
}

internal sealed class FakeProspectRepository : IProspectRepository
{
    public List<Prospect> Prospects { get; } = [];

    public Task<Prospect?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Prospects.FirstOrDefault(p => p.Id == id));
    public Task<IReadOnlyList<Prospect>> ListAllAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Prospect>>(Prospects.ToList());
    public Task<IReadOnlyList<Prospect>> ListByImportAsync(Guid importId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Prospect>>(Prospects.Where(p => p.ImportId == importId).ToList());
    public Task<IReadOnlyList<Prospect>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Prospect>>(Prospects.Where(p => ids.Contains(p.Id)).ToList());
    public void Add(Prospect prospect) => Prospects.Add(prospect);
    public void Remove(Prospect prospect) => Prospects.Remove(prospect);
}

internal sealed class FakeProspectImportRepository : IProspectImportRepository
{
    public List<ProspectImport> Imports { get; } = [];
    public Task<ProspectImport?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Imports.FirstOrDefault(i => i.Id == id));
    public void Add(ProspectImport import) => Imports.Add(import);
    public void Remove(ProspectImport import) => Imports.Remove(import);
}

internal sealed class FakeImportTemplateRepository : IImportTemplateRepository
{
    public List<ImportTemplate> Templates { get; } = [];

    public Task<ImportTemplate?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Templates.FirstOrDefault(t => t.Id == id));
    public Task<bool> NameExistsAsync(ImportTemplateKind kind, string name, Guid? exceptId, CancellationToken ct = default) =>
        Task.FromResult(Templates.Any(t => t.Kind == kind && t.Id != exceptId && TextNormalizer.ForSearch(t.Name) == TextNormalizer.ForSearch(name)));
    public void Add(ImportTemplate template) => Templates.Add(template);
    public void Remove(ImportTemplate template) => Templates.Remove(template);
}

/// <summary>Leitor que devolve linhas fixas (o leitor real e testado em Infrastructure).</summary>
internal sealed class FakeSpreadsheetReader(params string[][] rows) : ISpreadsheetReader
{
    public string? RequestedSheet { get; private set; }

    public Task<Result<SpreadsheetData>> ReadAsync(Stream file, string fileName, string? sheetName = null, CancellationToken ct = default)
    {
        RequestedSheet = sheetName;
        return Task.FromResult<Result<SpreadsheetData>>(new SpreadsheetData(["Plan1"], "Plan1", rows));
    }
}

internal sealed class FakeAiService(Func<SpreadsheetAnalysisRequest, SpreadsheetSuggestion>? analyze = null) : IAiService
{
    public SpreadsheetAnalysisRequest? LastRequest { get; private set; }

    public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default) => Task.FromResult(analyze is not null);
    public Task<string> SummarizePortfolioChangesAsync(string insurerName, DateOnly referenceMonth, IReadOnlyList<string> changes, CancellationToken cancellationToken = default) =>
        Task.FromResult(string.Empty);

    public Task<SpreadsheetSuggestion> AnalyzeSpreadsheetAsync(SpreadsheetAnalysisRequest request, CancellationToken cancellationToken = default)
    {
        LastRequest = request;
        return analyze is null ? throw new AiUnavailableException("offline") : Task.FromResult(analyze(request));
    }

    public LlmChoice? LastTest { get; private set; }

    public Task<AiProvidersInfo> GetProvidersAsync(CancellationToken cancellationToken = default) =>
        analyze is null
            ? throw new AiUnavailableException("offline")
            : Task.FromResult(new AiProvidersInfo("anthropic", "medium",
                [new("anthropic", "Anthropic (Claude)", true, "claude-opus-5-5", []), new("groq", "Groq", false, "openai/gpt-oss-120b", [])]));

    public Task<AiConnectionTest> TestConnectionAsync(LlmChoice choice, CancellationToken cancellationToken = default)
    {
        LastTest = choice;
        return analyze is null
            ? throw new AiUnavailableException("offline")
            : Task.FromResult(new AiConnectionTest(true, choice.Provider, choice.Model, 120, "ok"));
    }

    /// <summary>Resposta da IA para a analise da carteira; nulo = IA fora do ar.</summary>
    public Func<PortfolioAnalysisRequest, PortfolioAnalysisResult>? Analysis { get; set; }
    public PortfolioAnalysisRequest? LastAnalysis { get; private set; }

    public Task<PortfolioAnalysisResult> AnalyzePortfolioAsync(PortfolioAnalysisRequest request, CancellationToken cancellationToken = default)
    {
        LastAnalysis = request;
        return Analysis is null ? throw new AiUnavailableException("offline") : Task.FromResult(Analysis(request));
    }

    /// <summary>Resposta da IA para os posts; nulo = IA fora do ar.</summary>
    public Func<SocialPostsRequest, SocialPostsResult>? Social { get; set; }
    public SocialPostsRequest? LastSocialRequest { get; private set; }
    public SocialRewriteRequest? LastRewrite { get; private set; }

    public Task<SocialPostsResult> GenerateSocialPostsAsync(SocialPostsRequest request, CancellationToken cancellationToken = default)
    {
        LastSocialRequest = request;
        return Social is null ? throw new AiUnavailableException("offline") : Task.FromResult(Social(request));
    }

    public Task<BirthdayMessageResult> WriteBirthdayMessageAsync(BirthdayMessageRequest request, CancellationToken cancellationToken = default) =>
        throw new AiUnavailableException("offline");

    public Task<SocialRewriteResult> RewriteSocialPostAsync(SocialRewriteRequest request, CancellationToken cancellationToken = default)
    {
        LastRewrite = request;
        return Social is null
            ? throw new AiUnavailableException("offline")
            : Task.FromResult(new SocialRewriteResult(new SocialAiPost("Título refeito", null, "Legenda refeita", null, [], []), "fake/model"));
    }
}

internal sealed class FakeAiSettingsRepository(AiSettings? saved = null) : IAiSettingsRepository
{
    public AiSettings? Saved { get; private set; } = saved;
    public Task<AiSettings?> GetAsync(CancellationToken ct = default) => Task.FromResult(Saved);
    public void Add(AiSettings settings) => Saved = settings;
    public void Remove(AiSettings settings) => Saved = null;
}

internal sealed class FakeDeliveryRepository : Vitta.Application.Features.Social.ISocialDeliveryRepository
{
    public List<Vitta.Domain.Social.SocialPostDelivery> Items { get; } = [];
    public Task<IReadOnlyList<Vitta.Application.Features.Social.QueueClient>> ClientsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Vitta.Application.Features.Social.QueueClient>>([]);
    public Task<IReadOnlyList<Vitta.Application.Features.Social.QueueClient>> ProspectsAsync(CancellationToken ct = default) => ClientsAsync(ct);
    public Task<IReadOnlyList<Vitta.Domain.Social.SocialPostDelivery>> ListByProspectAsync(Guid prospectId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Vitta.Domain.Social.SocialPostDelivery>>(Items.Where(d => d.ProspectId == prospectId).ToList());
    public Task<IReadOnlyList<Vitta.Domain.Social.SocialPostDelivery>> ListAsync(Guid postId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Vitta.Domain.Social.SocialPostDelivery>>(Items.Where(d => d.PostId == postId).ToList());
    public Task<Vitta.Domain.Social.SocialPostDelivery?> GetAsync(Guid postId, Guid contactId, CancellationToken ct = default) =>
        Task.FromResult(Items.FirstOrDefault(d => d.PostId == postId && d.ContactId == contactId));
    public Task<int> CountSentAsync(Guid? userId, DateTimeOffset since, CancellationToken ct = default) => Task.FromResult(0);
    public void Add(Vitta.Domain.Social.SocialPostDelivery delivery) => Items.Add(delivery);
    public void Remove(Vitta.Domain.Social.SocialPostDelivery delivery) => Items.Remove(delivery);
    public Task ClearAsync(Guid postId, CancellationToken ct = default) { Items.RemoveAll(d => d.PostId == postId); return Task.CompletedTask; }
}

internal sealed class FakeContactLogRepository : IContactLogRepository
{
    public List<ContactLog> Logs { get; } = [];
    public Task<ContactLog?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Logs.FirstOrDefault(l => l.Id == id));
    public Task<IReadOnlyList<ContactLog>> ListByProspectAsync(Guid prospectId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ContactLog>>(Logs.Where(l => l.ProspectId == prospectId).ToList());
    public void Add(ContactLog log) => Logs.Add(log);
    public void Remove(ContactLog log) => Logs.Remove(log);
}
