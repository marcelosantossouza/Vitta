using Vitta.Domain.Imports;

namespace Vitta.Application.Abstractions.Ai;

/// <summary>
/// Porta para a camada de IA (servico Python em src/Vitta.AI). A Application so conhece esta interface;
/// a implementacao HTTP fica em Vitta.Infrastructure.
/// </summary>
public interface IAiService
{
    Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default);

    /// <summary>Gera um resumo em linguagem natural das mudancas de carteira de um mes.</summary>
    Task<string> SummarizePortfolioChangesAsync(string insurerName, DateOnly referenceMonth, IReadOnlyList<string> changes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pede para a IA entender o layout de uma planilha: onde esta o cabecalho e qual coluna alimenta cada campo.
    /// Lanca <see cref="AiUnavailableException"/> se o servico nao responder.
    /// </summary>
    Task<SpreadsheetSuggestion> AnalyzeSpreadsheetAsync(SpreadsheetAnalysisRequest request, CancellationToken cancellationToken = default);

    /// <summary>Provedores que o servico de IA conhece e se cada um tem chave configurada. Lanca <see cref="AiUnavailableException"/>.</summary>
    Task<AiProvidersInfo> GetProvidersAsync(CancellationToken cancellationToken = default);

    /// <summary>Chamada minima para conferir se provedor + modelo respondem. Lanca <see cref="AiUnavailableException"/> se o servico estiver fora.</summary>
    Task<AiConnectionTest> TestConnectionAsync(LlmChoice choice, CancellationToken cancellationToken = default);

    /// <summary>Escreve os posts do calendario (um por espaco). Lanca <see cref="AiUnavailableException"/> se a IA nao responder.</summary>
    Task<SocialPostsResult> GenerateSocialPostsAsync(SocialPostsRequest request, CancellationToken cancellationToken = default);

    /// <summary>Refaz o texto de um post. Lanca <see cref="AiUnavailableException"/>.</summary>
    Task<SocialRewriteResult> RewriteSocialPostAsync(SocialRewriteRequest request, CancellationToken cancellationToken = default);

    /// <summary>Mensagem de aniversario com {nome} e {corretora} (nada do cliente vai para a IA). Lanca <see cref="AiUnavailableException"/>.</summary>
    Task<BirthdayMessageResult> WriteBirthdayMessageAsync(BirthdayMessageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Comentario da analise da carteira sobre numeros ja calculados. Lanca <see cref="AiUnavailableException"/>.</summary>
    Task<PortfolioAnalysisResult> AnalyzePortfolioAsync(PortfolioAnalysisRequest request, CancellationToken cancellationToken = default);
}

// ---------- Analise da carteira ----------

/// <param name="Facts">Numeros da carteira em texto, calculados pela Vitta (clientes anonimizados: "Cliente 1").</param>
public sealed record PortfolioAnalysisRequest(string BrokerName, string Facts, LlmChoice? Llm = null);

/// <param name="Model">"anthropic/claude-sonnet-5-5".</param>
public sealed record PortfolioAnalysisResult(string Summary, IReadOnlyList<string> Highlights, IReadOnlyList<string> Attention, string Model);

// ---------- Redes sociais ----------

public sealed record SocialAiBrand(string Name, string? Susep, string? SiteUrl, string? City);

/// <param name="TopicKind">"Insurer", "InsuranceType" ou "General".</param>
public sealed record SocialAiSlot(string Date, string TopicKind, string TopicLabel);

/// <param name="Tone">"Friendly" ou "Formal".</param>
/// <param name="Avoid">Titulos recentes, para nao repetir.</param>
public sealed record SocialPostsRequest(
    SocialAiBrand Brand, string Tone, IReadOnlyList<string> Hashtags, IReadOnlyList<SocialAiSlot> Slots, IReadOnlyList<string> Avoid,
    LlmChoice? Llm = null);

/// <param name="PhotoQuery">Busca sugerida para o banco de fotos (em ingles).</param>
public sealed record SocialAiPost(
    string Headline, string? Subtitle, string Caption, string? GoogleSummary, IReadOnlyList<string> Hashtags, IReadOnlyList<string> ComplianceNotes,
    string? PhotoQuery = null);

/// <param name="Model">"anthropic/claude-haiku-5-5".</param>
public sealed record SocialPostsResult(IReadOnlyList<SocialAiPost> Posts, string Model);

public sealed record SocialAiCurrentPost(string TopicKind, string TopicLabel, string Headline, string? Subtitle, string Caption, string? GoogleSummary);

public sealed record SocialRewriteRequest(
    SocialAiBrand Brand, string Tone, IReadOnlyList<string> Hashtags, SocialAiCurrentPost Post, string? Instruction, LlmChoice? Llm = null);

/// <param name="Avoid">Mensagens ja usadas (modelos, sem o nome do cliente), para nao repetir.</param>
public sealed record BirthdayMessageRequest(string Tone, string? Instruction, IReadOnlyList<string> Avoid, LlmChoice? Llm = null);

public sealed record BirthdayMessageResult(string Text, string Model);

public sealed record SocialRewriteResult(SocialAiPost Post, string Model);

/// <summary>Qual IA usar num pedido. Nulo = padroes do .env do servico de IA.</summary>
/// <param name="Provider">"anthropic" ou "groq".</param>
public sealed record LlmChoice(string Provider, string Model, string Effort);

public sealed record AiModelOption(string Id, string Label, string Note);

public sealed record AiProviderInfo(string Id, string Label, bool Configured, string DefaultModel, IReadOnlyList<AiModelOption> Models);

public sealed record AiProvidersInfo(string DefaultProvider, string DefaultEffort, IReadOnlyList<AiProviderInfo> Providers);

public sealed record AiConnectionTest(bool Ok, string Provider, string Model, int? LatencyMs, string Message);

/// <param name="Rows">Primeiras linhas da aba, ja mascaradas (digitos e e-mails) para nao expor dados pessoais.</param>
public sealed record SpreadsheetAnalysisRequest(
    ImportTemplateKind Kind, string FileName, string? SheetName, IReadOnlyList<string[]> Rows, IReadOnlyList<ImportField> Fields,
    LlmChoice? Llm = null);

/// <param name="AnalyzedBy">"ai" quando um LLM respondeu; "heuristic" quando foi feito por nomes de coluna.</param>
public sealed record SpreadsheetSuggestion(
    int HeaderRow, IReadOnlyList<SuggestedColumn> Columns, string? SuggestedName, string? Notes, string Confidence, string AnalyzedBy);

/// <param name="ColumnNumber">Coluna na planilha, comecando em 1 (A = 1).</param>
public sealed record SuggestedColumn(string Field, int ColumnNumber);

public sealed class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
