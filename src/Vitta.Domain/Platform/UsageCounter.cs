using Vitta.Domain.Common;

namespace Vitta.Domain.Platform;

/// <summary>
/// Contador mensal de uso por corretora (base da cobranca): chamadas de IA por recurso, tokens e e-mails enviados.
/// Nao e filtrado por corretora: so a Vitta le, e quem grava informa a corretora.
/// </summary>
public sealed class UsageCounter : Entity
{
    public const string Email = "email";
    public const string AiPrefix = "ai:";

    private UsageCounter() { } // EF

    /// <summary>Nulo = uso da propria Vitta (ex.: superadmin testando a IA).</summary>
    public Guid? TenantId { get; private set; }

    /// <summary>Primeiro dia do mes.</summary>
    public DateOnly Month { get; private set; }

    /// <summary>"email", "ai:social", "ai:portfolio", "ai:spreadsheet"...</summary>
    public string Metric { get; private set; } = null!;

    public long Count { get; private set; }
    public long InputTokens { get; private set; }
    public long OutputTokens { get; private set; }

    public static UsageCounter Create(Guid? tenantId, DateOnly month, string metric) =>
        new() { TenantId = tenantId, Month = new DateOnly(month.Year, month.Month, 1), Metric = metric };

    public void Add(long count, long inputTokens, long outputTokens)
    {
        Count += count;
        InputTokens += inputTokens;
        OutputTokens += outputTokens;
        Touch();
    }
}
