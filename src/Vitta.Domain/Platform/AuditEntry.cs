using Vitta.Domain.Common;

namespace Vitta.Domain.Platform;

/// <summary>Registro de auditoria das acoes da equipe da Vitta (quem, o que, em qual corretora, quando).</summary>
public sealed class AuditEntry : Entity
{
    private AuditEntry() { } // EF

    public Guid? ActorUserId { get; private set; }
    public string ActorEmail { get; private set; } = null!;

    /// <summary>Codigo curto: "tenant.update", "support.enter", "ai.update"...</summary>
    public string Action { get; private set; } = null!;

    public Guid? TenantId { get; private set; }
    public string? Details { get; private set; }

    public static AuditEntry Create(Guid? actorUserId, string actorEmail, string action, Guid? tenantId, string? details, DateTimeOffset at) => new()
    {
        ActorUserId = actorUserId,
        ActorEmail = Trim(actorEmail, 200) ?? "?",
        Action = Trim(action, 60) ?? "?",
        TenantId = tenantId,
        Details = Trim(details, 2000),
        CreatedAt = at,
    };

    private static string? Trim(string? s, int max)
    {
        var t = (s ?? string.Empty).Trim();
        return t.Length == 0 ? null : t.Length > max ? t[..max] : t;
    }
}
