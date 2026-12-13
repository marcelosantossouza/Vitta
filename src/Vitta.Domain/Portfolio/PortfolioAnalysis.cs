using Vitta.Domain.Common;

namespace Vitta.Domain.Portfolio;

/// <summary>Por que a analise foi gerada.</summary>
public enum AnalysisTrigger
{
    Weekly = 1,
    /// <summary>Carteira importada, ocorrencia ou alteracao manual (juntadas depois de um tempo sem mudancas).</summary>
    Changes = 2,
    /// <summary>Botao "Gerar agora".</summary>
    Manual = 3,
    /// <summary>Planos com analise mensal: no dia 1 de cada mes.</summary>
    Monthly = 4,
}

public enum AnalysisEmailStatus
{
    Sent = 1,
    /// <summary>Servidor de e-mail (SMTP) nao configurado: a analise fica so no sistema.</summary>
    EmailNotConfigured = 2,
    NoRecipients = 3,
    Failed = 4,
    /// <summary>Gerada pelo botao, sem enviar.</summary>
    NotRequested = 5,
}

/// <summary>
/// Analise da carteira enviada aos administradores. Os numeros sao calculados pelo sistema (guardados em JSON, do jeito
/// que foram enviados); a IA so escreve o comentario. Fica salva como historico.
/// </summary>
public sealed class PortfolioAnalysis : AggregateRoot, ITenantOwned
{
    public const int MaxSummary = 6000;
    public const int MaxList = 4000;

    /// <summary>Corretora dona do registro (preenchida pelo banco ao salvar).</summary>
    public Guid TenantId { get; private set; }

    private PortfolioAnalysis() { } // EF

    public AnalysisTrigger Trigger { get; private set; }
    /// <summary>Ultimo mes importado que a analise cobre.</summary>
    public DateOnly ReferenceMonth { get; private set; }
    /// <summary>Numeros calculados (PortfolioMetricsDto em JSON).</summary>
    public string MetricsJson { get; private set; } = null!;
    /// <summary>Ultima alteracao da carteira considerada (para nao gerar de novo sem mudancas).</summary>
    public DateTimeOffset DataChangedAt { get; private set; }

    /// <summary>Comentario da IA; nulo quando a IA nao respondeu (o e-mail sai so com os numeros).</summary>
    public string? Summary { get; private set; }
    /// <summary>Destaques, um por linha.</summary>
    public string? Highlights { get; private set; }
    /// <summary>Pontos de atencao, um por linha.</summary>
    public string? Attention { get; private set; }
    public string? Model { get; private set; }
    public string? AiError { get; private set; }

    public AnalysisEmailStatus EmailStatus { get; private set; }
    /// <summary>Destinatarios separados por ";".</summary>
    public string? Recipients { get; private set; }
    public string? EmailError { get; private set; }
    public string? RequestedByName { get; private set; }

    public static PortfolioAnalysis Create(AnalysisTrigger trigger, DateOnly referenceMonth, string metricsJson, DateTimeOffset dataChangedAt, string? requestedBy) => new()
    {
        Trigger = trigger,
        ReferenceMonth = referenceMonth,
        MetricsJson = metricsJson,
        DataChangedAt = dataChangedAt,
        EmailStatus = AnalysisEmailStatus.NotRequested,
        RequestedByName = Limit(requestedBy, 120),
    };

    public void SetCommentary(string summary, IEnumerable<string> highlights, IEnumerable<string> attention, string? model)
    {
        Summary = Limit(summary, MaxSummary);
        Highlights = Lines(highlights);
        Attention = Lines(attention);
        Model = Limit(model, 120);
        AiError = null;
    }

    public void SetAiFailure(string error) => AiError = Limit(error, 500);

    public void SetEmail(AnalysisEmailStatus status, IReadOnlyCollection<string> recipients, string? error = null)
    {
        EmailStatus = status;
        Recipients = recipients.Count == 0 ? null : Limit(string.Join(';', recipients), 2000);
        EmailError = Limit(error, 500);
        Touch();
    }

    public IReadOnlyList<string> HighlightList => Split(Highlights);
    public IReadOnlyList<string> AttentionList => Split(Attention);

    private static IReadOnlyList<string> Split(string? value) =>
        (value ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? Lines(IEnumerable<string> values)
    {
        var joined = string.Join('\n', values.Select(v => v.Replace('\n', ' ').Trim()).Where(v => v.Length > 0));
        return joined.Length == 0 ? null : Limit(joined, MaxList);
    }

    private static string? Limit(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var v && v.Length > max ? v[..max] : value.Trim();
}
