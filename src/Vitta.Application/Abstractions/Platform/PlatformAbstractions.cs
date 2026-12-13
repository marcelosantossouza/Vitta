using System.Collections.Concurrent;
using Vitta.Domain.Imports;
using Vitta.Domain.Platform;

namespace Vitta.Application.Abstractions.Platform;

public interface IPlatformSettingsRepository
{
    /// <summary>A linha unica (com tracking); nula enquanto ninguem salvou nada.</summary>
    Task<PlatformSettings?> GetAsync(CancellationToken ct = default);
    void Add(PlatformSettings settings);
}

public interface IAuditRepository
{
    void Add(AuditEntry entry);
    Task<IReadOnlyList<AuditEntry>> ListAsync(Guid? tenantId, int take, CancellationToken ct = default);
}

public interface IAnnouncementRepository
{
    Task<Announcement?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Announcement>> ListAsync(int take, CancellationToken ct = default);
    Task<IReadOnlyList<Announcement>> ListVisibleAsync(DateTimeOffset now, CancellationToken ct = default);
    void Add(Announcement announcement);
}

public interface ILibraryTemplateRepository
{
    Task<LibraryTemplate?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<LibraryTemplate>> ListAsync(ImportTemplateKind? kind, bool includeInactive, CancellationToken ct = default);
    Task<bool> NameExistsAsync(ImportTemplateKind kind, string name, Guid? exceptId, CancellationToken ct = default);
    void Add(LibraryTemplate template);
    void Remove(LibraryTemplate template);
}

/// <summary>Retrato mensal do porte (apolices ativas e usuarios) de cada corretora.</summary>
public interface IPlanUsageRepository
{
    Task<PlanUsage?> GetAsync(Guid tenantId, DateOnly month, CancellationToken ct = default);
    Task<IReadOnlyList<PlanUsage>> ListAsync(Guid? tenantId, DateOnly fromMonth, CancellationToken ct = default);
    void Add(PlanUsage usage);
}

/// <summary>
/// Conta o uso por corretora (IA e e-mail) num contexto proprio: grava na hora, mesmo que o caso de uso nao salve
/// nada, e nunca derruba o caso de uso (erro so vai para o log).
/// </summary>
public interface IUsageRecorder
{
    /// <param name="metric">Ver <see cref="UsageCounter"/>: "email", "ai:social"...</param>
    Task RecordAsync(string metric, long count = 1, long inputTokens = 0, long outputTokens = 0, CancellationToken ct = default);
}

public sealed record UsageRow(Guid? TenantId, DateOnly Month, string Metric, long Count, long InputTokens, long OutputTokens);

/// <summary>Numeros que cruzam corretoras (so a equipe da Vitta ve). Nunca devolvem dados de clientes.</summary>
public interface IPlatformQueries
{
    Task<IReadOnlyList<UsageRow>> UsageAsync(DateOnly fromMonth, Guid? tenantId, CancellationToken ct = default);

    /// <summary>Atividade de cada corretora desde <paramref name="since"/>.</summary>
    Task<IReadOnlyDictionary<Guid, TenantActivity>> ActivityAsync(DateTimeOffset since, CancellationToken ct = default);

    /// <summary>Dominio proprio do site de cada corretora.</summary>
    Task<IReadOnlyDictionary<Guid, string>> HostsAsync(CancellationToken ct = default);

    /// <summary>Administrador principal (ou o primeiro admin ativo) de cada corretora: nome, e-mail e celular.</summary>
    Task<IReadOnlyList<TenantAdminContact>> AdminContactsAsync(CancellationToken ct = default);

    Task<TenantBookNumbers> BookNumbersAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>Apolices ativas e usuarios ativos de cada corretora (porte para o plano).</summary>
    Task<IReadOnlyDictionary<Guid, PlanCounts>> PlanCountsAsync(Guid? tenantId = null, CancellationToken ct = default);
    Task<TenantSetupStatus> SetupAsync(Guid tenantId, CancellationToken ct = default);
}

/// <param name="Imports">Importacoes de carteira no periodo.</param>
/// <param name="PoliciesCreated">Apolices novas no periodo.</param>
/// <param name="Analyses">Analises da carteira no periodo.</param>
/// <param name="AiPosts">Posts escritos pela IA no periodo.</param>
public sealed record TenantActivity(int Imports, int PoliciesCreated, int Analyses, int AiPosts);

public sealed record PlanCounts(int ActivePolicies, int Users);

public sealed record TenantAdminContact(Guid TenantId, Guid UserId, string Name, string Email, string? Phone, bool IsPrimary);

public sealed record TenantBookNumbers(int Clients, int ActivePolicies, int Policies, int Prospects, int Imports, DateTimeOffset? LastImportAt);

public sealed record TenantSetupStatus(
    int InsurersWithImports, int Templates, bool SiteEnabled, bool SiteHasSusep, int NotificationRecipients, int SocialAccounts, bool LeadPageEnabled);

/// <summary>Ultimo backup do banco (arquivos do servico de backup) e ultimo teste de restauracao.</summary>
public interface IBackupStatusReader
{
    BackupStatus Read();
}

/// <param name="Configured">A API enxerga a pasta de backups.</param>
public sealed record BackupStatus(bool Configured, DateTimeOffset? LastBackupAt, long? LastBackupBytes, int Files, DateTimeOffset? LastRestoreTestAt, bool? LastRestoreTestOk, string? LastRestoreTestMessage);

/// <summary>Ultima execucao e erros recentes das tarefas automaticas (memoria do processo; zera ao reiniciar).</summary>
public interface IJobMonitor
{
    void Ran(string job, DateTimeOffset at);
    void Failed(string job, DateTimeOffset at, string error);
    IReadOnlyList<JobStatus> Snapshot();
}

public sealed record JobError(DateTimeOffset At, string Message);

public sealed record JobStatus(string Job, DateTimeOffset? LastRunAt, DateTimeOffset? LastErrorAt, IReadOnlyList<JobError> RecentErrors);

public sealed class JobMonitor : IJobMonitor
{
    private const int MaxErrors = 10;
    private readonly ConcurrentDictionary<string, State> _jobs = new();

    private sealed class State
    {
        public DateTimeOffset? LastRunAt;
        public readonly List<JobError> Errors = [];
    }

    public void Ran(string job, DateTimeOffset at)
    {
        var s = _jobs.GetOrAdd(job, _ => new State());
        lock (s)
        {
            s.LastRunAt = at;
        }
    }

    public void Failed(string job, DateTimeOffset at, string error)
    {
        var s = _jobs.GetOrAdd(job, _ => new State());
        lock (s)
        {
            s.LastRunAt = at;
            s.Errors.Insert(0, new JobError(at, error.Length > 500 ? error[..500] : error));
            if (s.Errors.Count > MaxErrors)
            {
                s.Errors.RemoveAt(s.Errors.Count - 1);
            }
        }
    }

    public IReadOnlyList<JobStatus> Snapshot() =>
        _jobs.OrderBy(j => j.Key).Select(j =>
        {
            lock (j.Value)
            {
                return new JobStatus(j.Key, j.Value.LastRunAt, j.Value.Errors.FirstOrDefault()?.At, j.Value.Errors.ToList());
            }
        }).ToList();
}

/// <summary>Quem esta agindo: usuario logado e, no modo suporte, o superadmin por tras.</summary>
public interface IActorContext
{
    Guid? UserId { get; }
    string Email { get; }

    /// <summary>Superadmin usando "entrar como" a corretora.</summary>
    bool IsSupport { get; }
}
