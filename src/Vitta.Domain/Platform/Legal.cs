using Vitta.Domain.Common;

namespace Vitta.Domain.Platform;

// Termos de uso, politica de privacidade e acordo de tratamento de dados (LGPD) (#20).
// O texto fica no site; aqui ficam a versao vigente e o registro de quem aceitou, quando e de onde.

public static class LegalDocuments
{
    /// <summary>Versao vigente dos tres documentos. Mudou o texto: troque a data (quem aceitou a anterior aceita de novo).</summary>
    public const string CurrentVersion = "2026-12-13";

    public const string All = "termos,privacidade,tratamento-de-dados";
}

/// <summary>Aceite registrado (prova do consentimento): quem, de qual corretora, qual versao, quando, IP e navegador.</summary>
public sealed class LegalAcceptance : Entity
{
    private LegalAcceptance() { } // EF

    public Guid? TenantId { get; private set; }
    public Guid? UserId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string Version { get; private set; } = string.Empty;
    public string Documents { get; private set; } = string.Empty;

    /// <summary>"cadastro", "proposta" ou "sistema".</summary>
    public string Source { get; private set; } = string.Empty;

    public DateTimeOffset AcceptedAt { get; private set; }
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }

    public static LegalAcceptance Create(Guid? tenantId, Guid? userId, string email, string source, DateTimeOffset now, string? ip, string? userAgent) =>
        new()
        {
            TenantId = tenantId, UserId = userId, Email = email.Trim().ToLowerInvariant(), Version = LegalDocuments.CurrentVersion,
            Documents = LegalDocuments.All, Source = source, AcceptedAt = now, Ip = Cut(ip, 64), UserAgent = Cut(userAgent, 300),
        };

    private static string? Cut(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Length > max ? v[..max] : v;
}
