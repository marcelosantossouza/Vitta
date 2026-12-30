using System.Net.Http.Json;
using System.Text.Json;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Platform;

namespace Vitta.Infrastructure.Ai;

/// <summary>Cliente HTTP para o servico Python de IA (FastAPI em src/Vitta.AI).</summary>
/// <remarks>Cada chamada que deu certo e contada por corretora (chamadas e tokens), para a cobranca.</remarks>
internal sealed class HttpAiService(HttpClient http, IUsageRecorder usage) : IAiService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("health", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    public async Task<string> SummarizePortfolioChangesAsync(string insurerName, DateOnly referenceMonth, IReadOnlyList<string> changes, CancellationToken cancellationToken = default)
    {
        var request = new SummarizeRequest(insurerName, referenceMonth.ToString("yyyy-MM"), changes);
        using var response = await http.PostAsJsonAsync("v1/portfolio/summarize", request, Json, cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<SummarizeResponse>(Json, cancellationToken);
        return body?.Summary ?? string.Empty;
    }

    public async Task<SpreadsheetSuggestion> AnalyzeSpreadsheetAsync(SpreadsheetAnalysisRequest request, CancellationToken cancellationToken = default)
    {
        var body = new AnalyzeRequest(
            request.Kind.ToString(), request.FileName, request.SheetName, request.Rows,
            request.Fields.Select(f => new AnalyzeField(f.Key, f.Label, f.Required, f.Multiple, f.Description, f.Synonyms)).ToList(),
            request.Llm);
        try
        {
            using var response = await http.PostAsJsonAsync("v1/spreadsheets/analyze", body, Json, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // 503 = servico no ar mas sem chave da Anthropic (modo offline).
                throw new AiUnavailableException($"Serviço de IA respondeu {(int)response.StatusCode}.");
            }

            var result = await ReadAndCountAsync<AnalyzeResponse>(response, "ai:spreadsheet", cancellationToken);
            return new SpreadsheetSuggestion(
                result.HeaderRow,
                (result.Columns ?? []).Select(c => new SuggestedColumn(c.Field, c.ColumnNumber)).ToList(),
                result.SuggestedName, result.Notes, result.Confidence ?? "low", "ai");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new AiUnavailableException("Serviço de IA indisponível.", ex);
        }
    }

    public async Task<AiProvidersInfo> GetProvidersAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("v1/llm/providers", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiUnavailableException($"Serviço de IA respondeu {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<AiProvidersInfo>(Json, cancellationToken)
                ?? throw new AiUnavailableException("Resposta vazia do serviço de IA.");
        }
        catch (Exception ex) when (IsTransport(ex, cancellationToken))
        {
            throw new AiUnavailableException("Serviço de IA indisponível.", ex);
        }
    }

    public async Task<AiConnectionTest> TestConnectionAsync(LlmChoice choice, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("v1/llm/test", choice, Json, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiUnavailableException($"Serviço de IA respondeu {(int)response.StatusCode}.");
            }

            return await ReadAndCountAsync<AiConnectionTest>(response, "ai:test", cancellationToken);
        }
        catch (Exception ex) when (IsTransport(ex, cancellationToken))
        {
            throw new AiUnavailableException("Serviço de IA indisponível.", ex);
        }
    }

    public Task<PortfolioAnalysisResult> AnalyzePortfolioAsync(PortfolioAnalysisRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<PortfolioAnalysisRequest, PortfolioAnalysisResult>("v1/portfolio/analysis", "ai:portfolio", request, cancellationToken);

    public Task<SocialPostsResult> GenerateSocialPostsAsync(SocialPostsRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<SocialPostsRequest, SocialPostsResult>("v1/social/posts", "ai:social", request, cancellationToken);

    public Task<SocialRewriteResult> RewriteSocialPostAsync(SocialRewriteRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<SocialRewriteRequest, SocialRewriteResult>("v1/social/rewrite", "ai:social", request, cancellationToken);

    public Task<BirthdayMessageResult> WriteBirthdayMessageAsync(BirthdayMessageRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<BirthdayMessageRequest, BirthdayMessageResult>("v1/social/birthday", "ai:social", request, cancellationToken);

    /// <summary>POST com JSON; qualquer falha (fora do ar, 503 sem chave, resposta estranha) vira <see cref="AiUnavailableException"/>.</summary>
    private async Task<TResponse> PostAsync<TRequest, TResponse>(string path, string metric, TRequest body, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(path, body, Json, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadDetailAsync(response, cancellationToken);
                throw new AiUnavailableException($"Serviço de IA respondeu {(int)response.StatusCode}{(detail is null ? "" : $": {detail}")}.");
            }

            return await ReadAndCountAsync<TResponse>(response, metric, cancellationToken);
        }
        catch (Exception ex) when (IsTransport(ex, cancellationToken))
        {
            throw new AiUnavailableException("Serviço de IA indisponível.", ex);
        }
    }

    /// <summary>Le a resposta e conta o uso (o servico devolve "usage": {inputTokens, outputTokens} quando o LLM respondeu).</summary>
    private async Task<T> ReadAndCountAsync<T>(HttpResponseMessage response, string metric, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        var result = JsonSerializer.Deserialize<T>(text, Json) ?? throw new AiUnavailableException("Resposta vazia do serviço de IA.");
        long input = 0, output = 0;
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object)
            {
                input = u.TryGetProperty("inputTokens", out var i) && i.TryGetInt64(out var iv) ? iv : 0;
                output = u.TryGetProperty("outputTokens", out var o) && o.TryGetInt64(out var ov) ? ov : 0;
            }
        }
        catch (JsonException)
        {
        }

        await usage.RecordAsync(metric, 1, input, output, ct);
        return result;
    }

    /// <summary>FastAPI devolve {"detail": "..."} nos erros.</summary>
    private static async Task<string?> ReadDetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()?[..Math.Min(d.GetString()!.Length, 300)] : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsTransport(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException or JsonException or NotSupportedException
        || (ex is TaskCanceledException && !ct.IsCancellationRequested);

    private sealed record SummarizeRequest(string InsurerName, string ReferenceMonth, IReadOnlyList<string> Changes);
    private sealed record SummarizeResponse(string Summary);

    private sealed record AnalyzeField(string Field, string Label, bool Required, bool Multiple, string Description, IReadOnlyList<string> Synonyms);
    private sealed record AnalyzeRequest(string Kind, string FileName, string? SheetName, IReadOnlyList<string[]> Rows, IReadOnlyList<AnalyzeField> Fields, LlmChoice? Llm);
    private sealed record AnalyzeColumn(string Field, int ColumnNumber);
    private sealed record AnalyzeResponse(int HeaderRow, IReadOnlyList<AnalyzeColumn>? Columns, string? SuggestedName, string? Notes, string? Confidence);
}
