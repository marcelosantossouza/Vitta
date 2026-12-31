using FluentValidation;
using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Social;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Platform;

// ---------- Dashboard da plataforma ----------

public sealed record DashboardTenantDto(
    Guid Id, string Name, TenantStatus Status, DateTimeOffset? LastAccessAt, int? IdleDays, TenantActivity Activity, long AiCalls, long Emails);

/// <param name="IdleTenants">Ativas/em teste sem acesso ha 15 dias ou mais (ou que nunca entraram).</param>
public sealed record PlatformDashboardDto(
    int Active, int Trial, int Suspended, int NewThisMonth, int Users, IReadOnlyList<DashboardTenantDto> IdleTenants,
    TenantActivity Last30Days, long AiCallsThisMonth, long AiTokensThisMonth, long EmailsThisMonth, IReadOnlyList<DashboardTenantDto> Tenants);

public sealed record GetPlatformDashboardQuery : IQuery<PlatformDashboardDto>;

public sealed class GetPlatformDashboardHandler(ITenantRepository tenants, IPlatformQueries queries, TimeProvider time)
    : IQueryHandler<GetPlatformDashboardQuery, PlatformDashboardDto>
{
    public const int IdleAfterDays = 15;

    public async ValueTask<PlatformDashboardDto> Handle(GetPlatformDashboardQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(Common.AppClock.ToBrazil(now));
        var month = new DateOnly(today.Year, today.Month, 1);
        var list = await tenants.ListAsync(ct);
        var activity = await queries.ActivityAsync(now.AddDays(-30), ct);
        var usage = (await queries.UsageAsync(month, null, ct)).Where(r => r.Month == month).ToList();
        var empty = new TenantActivity(0, 0, 0, 0);

        var rows = list.Select(t =>
        {
            var u = usage.Where(r => r.TenantId == t.Id).ToList();
            return new DashboardTenantDto(t.Id, t.Name, t.Status, t.LastAccessAt, t.LastAccessAt is { } at ? (int)(now - at).TotalDays : null,
                activity.GetValueOrDefault(t.Id, empty),
                u.Where(r => r.Metric.StartsWith(UsageCounter.AiPrefix, StringComparison.Ordinal)).Sum(r => r.Count),
                u.Where(r => r.Metric == UsageCounter.Email).Sum(r => r.Count));
        }).OrderByDescending(t => t.LastAccessAt ?? DateTimeOffset.MinValue).ToList();

        var idle = rows.Where(t => t.Status != TenantStatus.Suspended && (t.IdleDays is null || t.IdleDays >= IdleAfterDays)).ToList();
        var total = new TenantActivity(rows.Sum(r => r.Activity.Imports), rows.Sum(r => r.Activity.PoliciesCreated),
            rows.Sum(r => r.Activity.Analyses), rows.Sum(r => r.Activity.AiPosts));
        var ai = usage.Where(r => r.Metric.StartsWith(UsageCounter.AiPrefix, StringComparison.Ordinal)).ToList();
        return new PlatformDashboardDto(
            list.Count(t => t.Status == TenantStatus.Active), list.Count(t => t.Status == TenantStatus.Trial), list.Count(t => t.Status == TenantStatus.Suspended),
            list.Count(t => Common.AppClock.ToBrazil(t.CreatedAt) >= month.ToDateTime(TimeOnly.MinValue)), list.Sum(t => t.UserCount), idle, total,
            ai.Sum(r => r.Count), ai.Sum(r => r.InputTokens + r.OutputTokens), usage.Where(r => r.Metric == UsageCounter.Email).Sum(r => r.Count), rows);
    }
}

// ---------- Saude da plataforma ----------

public sealed record HealthCheckDto(string Key, string Label, string Status, string Detail);

/// <param name="Status">"ok", "warn" ou "error" para cada item.</param>
public sealed record PlatformHealthDto(DateTimeOffset CheckedAt, IReadOnlyList<HealthCheckDto> Checks, BackupStatus Backup, IReadOnlyList<JobStatus> Jobs);

public sealed record GetPlatformHealthQuery : IQuery<PlatformHealthDto>;

public sealed class GetPlatformHealthHandler(
    IAiService ai, IEmailSender email, SocialOptions social, ISecretProtector protector, IBackupStatusReader backup, IJobMonitor jobs, TimeProvider time,
    IPaymentGateway gateway, IBillingWebhookReader webhook)
    : IQueryHandler<GetPlatformHealthQuery, PlatformHealthDto>
{
    private static string Ago(TimeSpan span) => span.TotalHours < 1 ? "há menos de 1 hora"
        : span.TotalHours < 48 ? $"há {(int)span.TotalHours} h" : $"há {(int)span.TotalDays} dias";

    public async ValueTask<PlatformHealthDto> Handle(GetPlatformHealthQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var checks = new List<HealthCheckDto>();

        AiProvidersInfo? info = null;
        try
        {
            info = await ai.GetProvidersAsync(ct);
        }
        catch (AiUnavailableException)
        {
        }

        checks.Add(info is null
            ? new HealthCheckDto("ai", "Serviço de IA", "error", "Não respondeu. Confira o contêiner \"ai\".")
            : info.Providers.Any(p => p.Configured)
                ? new HealthCheckDto("ai", "Serviço de IA", "ok",
                    "No ar. Chave para: " + string.Join(", ", info.Providers.Where(p => p.Configured).Select(p => p.Label)) + ".")
                : new HealthCheckDto("ai", "Serviço de IA", "warn", "No ar, mas sem nenhuma chave de provedor no .env (VITTA_AI_*_API_KEY)."));

        checks.Add(email.IsConfigured
            ? new HealthCheckDto("smtp", "E-mail (SMTP)", "ok", $"Configurado: {email.Server.From} via {email.Server.Host}.")
            : new HealthCheckDto("smtp", "E-mail (SMTP)", "warn", "Sem SMTP no .env: resumos, análises e comunicados não saem."));

        checks.Add(social.EffectiveDryRun
            ? new HealthCheckDto("social", "Redes sociais", "warn", "Modo simulado: nada é publicado de verdade.")
            : protector.IsConfigured
                ? new HealthCheckDto("social", "Redes sociais", "ok", "Publicação real ligada.")
                : new HealthCheckDto("social", "Redes sociais", "error", "Publicação real sem Social__TokenKey no .env."));

        var b = backup.Read();
        checks.Add(gateway.Mode switch
        {
            BillingMode.Production when !webhook.Configured =>
                new HealthCheckDto("billing", "Cobrança (Asaas)", "error", "Asaas em produção sem ASAAS_WEBHOOK_TOKEN: pagamentos não chegam ao Vitta."),
            BillingMode.Production => new HealthCheckDto("billing", "Cobrança (Asaas)", "ok", "Asaas em produção, webhook configurado."),
            BillingMode.Sandbox => new HealthCheckDto("billing", "Cobrança (Asaas)", "warn", "Asaas em sandbox (testes): nenhuma cobrança é real."),
            BillingMode.Simulated => new HealthCheckDto("billing", "Cobrança", "warn", "Modo simulado: nada é cobrado (só desenvolvimento)."),
            _ => new HealthCheckDto("billing", "Cobrança", "warn", "Sem ASAAS_API_KEY no .env: assinaturas não são cobradas."),
        });
        checks.Add(!b.Configured
            ? new HealthCheckDto("backup", "Backup do banco", "warn", "A API não enxerga a pasta de backups (Backup__Directory).")
            : b.LastBackupAt is not { } last
                ? new HealthCheckDto("backup", "Backup do banco", "error", "Nenhum backup encontrado.")
                : now - last > TimeSpan.FromHours(30)
                    ? new HealthCheckDto("backup", "Backup do banco", "error", $"Último backup {Ago(now - last)}.")
                    : new HealthCheckDto("backup", "Backup do banco", "ok", $"Último backup {Ago(now - last)} ({b.Files} guardado(s))."));
        checks.Add(b.LastRestoreTestAt is not { } test
            ? new HealthCheckDto("restore", "Teste de restauração", "warn", "Nenhum teste registrado. Rode scripts/restore-test.sh no servidor (docs/backup-restore.md).")
            : b.LastRestoreTestOk == true
                ? new HealthCheckDto("restore", "Teste de restauração", now - test > TimeSpan.FromDays(35) ? "warn" : "ok",
                    $"Passou em {Common.AppClock.ToBrazil(test):dd/MM/yyyy}. {b.LastRestoreTestMessage}".Trim())
                : new HealthCheckDto("restore", "Teste de restauração", "error",
                    $"Falhou em {Common.AppClock.ToBrazil(test):dd/MM/yyyy}: {b.LastRestoreTestMessage}"));

        var snapshot = jobs.Snapshot();
        foreach (var job in snapshot)
        {
            var recentError = job.LastErrorAt is { } e && now - e < TimeSpan.FromHours(24);
            checks.Add(new HealthCheckDto("job:" + job.Job, JobLabel(job.Job), recentError ? "warn" : "ok",
                job.LastRunAt is { } run ? $"Última execução {Common.AppClock.ToBrazil(run):dd/MM HH:mm}" + (recentError ? $" · erro: {job.RecentErrors[0].Message}" : "") : "Ainda não rodou."));
        }

        return new PlatformHealthDto(now, checks, b, snapshot);
    }

    public static string JobLabel(string job) => job switch
    {
        "digest" => "Tarefa: resumo diário",
        "client-mail" => "Tarefa: e-mails aos clientes",
        "analysis" => "Tarefa: análise da carteira",
        "social" => "Tarefa: postador das redes",
        "plans" => "Tarefa: porte das corretoras",
        "billing" => "Tarefa: valor das assinaturas",
        _ => "Tarefa: " + job,
    };
}

// ---------- Equipe Vitta ----------

public sealed record TeamMemberDto(Guid Id, string Name, string Email, bool IsActive, bool MustChangePassword, DateTimeOffset? LastLoginAt, bool IsMe);

public sealed record GetTeamQuery : IQuery<IReadOnlyList<TeamMemberDto>>;

public sealed class GetTeamHandler(IUserRepository users, ICurrentUser current) : IQueryHandler<GetTeamQuery, IReadOnlyList<TeamMemberDto>>
{
    public async ValueTask<IReadOnlyList<TeamMemberDto>> Handle(GetTeamQuery q, CancellationToken ct) =>
        (await users.ListSuperAdminsAsync(ct)).OrderBy(u => u.Name)
            .Select(u => new TeamMemberDto(u.Id, u.Name, u.Email, u.IsActive, u.MustChangePassword, u.LastLoginAt, u.Id == current.UserId)).ToList();
}

public sealed record InviteTeamMemberCommand(string Name, string Email, string TemporaryPassword) : ICommand<Result<Guid>>;

internal sealed class InviteTeamMemberValidator : AbstractValidator<InviteTeamMemberCommand>
{
    public InviteTeamMemberValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150).WithName("Nome");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200).WithName("E-mail");
    }
}

public sealed class InviteTeamMemberHandler(IUserRepository users, IPasswordHasher hasher, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<InviteTeamMemberCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(InviteTeamMemberCommand c, CancellationToken ct)
    {
        if (User.ValidatePassword(c.TemporaryPassword) is { IsFailure: true } weak)
        {
            return weak.Error;
        }

        var created = User.CreateSuperAdmin(c.Name, c.Email);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (await users.GetByEmailAsync(created.Value.Email, ct) is not null)
        {
            return UserErrors.EmailAlreadyExists;
        }

        created.Value.SetPasswordHash(hasher.Hash(created.Value, c.TemporaryPassword), temporary: true);
        users.Add(created.Value);
        audit.Write("team.invite", null, created.Value.Email);
        await uow.SaveChangesAsync(ct);
        return created.Value.Id;
    }
}

public sealed record SetTeamMemberActiveCommand(Guid Id, bool Active) : ICommand<Result>;

public sealed class SetTeamMemberActiveHandler(IUserRepository users, ICurrentUser current, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<SetTeamMemberActiveCommand, Result>
{
    public async ValueTask<Result> Handle(SetTeamMemberActiveCommand c, CancellationToken ct)
    {
        var team = await users.ListSuperAdminsAsync(ct);
        if (team.FirstOrDefault(u => u.Id == c.Id) is not { } member)
        {
            return UserErrors.NotFound(c.Id);
        }

        if (!c.Active && member.Id == current.UserId)
        {
            return UserErrors.CannotChangeOwnAccess;
        }

        if (c.Active)
        {
            member.Activate();
        }
        else
        {
            member.Deactivate();
        }

        audit.Write(c.Active ? "team.activate" : "team.deactivate", null, member.Email);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record ResetTeamMemberPasswordCommand(Guid Id, string TemporaryPassword) : ICommand<Result>;

public sealed class ResetTeamMemberPasswordHandler(IUserRepository users, IPasswordHasher hasher, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<ResetTeamMemberPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ResetTeamMemberPasswordCommand c, CancellationToken ct)
    {
        if ((await users.ListSuperAdminsAsync(ct)).FirstOrDefault(u => u.Id == c.Id) is not { } member)
        {
            return UserErrors.NotFound(c.Id);
        }

        if (User.ValidatePassword(c.TemporaryPassword) is { IsFailure: true } weak)
        {
            return weak;
        }

        member.SetPasswordHash(hasher.Hash(member, c.TemporaryPassword), temporary: true);
        audit.Write("team.reset-password", null, member.Email);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Comunicados ----------

public sealed record AnnouncementDto(
    Guid Id, string Title, string Body, bool ShowInApp, DateTimeOffset? ShowUntil, int EmailsSent, string CreatedBy, DateTimeOffset CreatedAt, bool Visible)
{
    public static AnnouncementDto From(Announcement a, DateTimeOffset now) =>
        new(a.Id, a.Title, a.Body, a.ShowInApp, a.ShowUntil, a.EmailsSent, a.CreatedBy, a.CreatedAt, a.IsVisible(now));
}

public sealed record GetAnnouncementsQuery : IQuery<IReadOnlyList<AnnouncementDto>>;

public sealed class GetAnnouncementsHandler(IAnnouncementRepository repo, TimeProvider time) : IQueryHandler<GetAnnouncementsQuery, IReadOnlyList<AnnouncementDto>>
{
    public async ValueTask<IReadOnlyList<AnnouncementDto>> Handle(GetAnnouncementsQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return (await repo.ListAsync(50, ct)).Select(a => AnnouncementDto.From(a, now)).ToList();
    }
}

/// <summary>Avisos ativos para a faixa do sistema da corretora.</summary>
public sealed record GetVisibleAnnouncementsQuery : IQuery<IReadOnlyList<AnnouncementDto>>;

public sealed class GetVisibleAnnouncementsHandler(IAnnouncementRepository repo, TimeProvider time)
    : IQueryHandler<GetVisibleAnnouncementsQuery, IReadOnlyList<AnnouncementDto>>
{
    public async ValueTask<IReadOnlyList<AnnouncementDto>> Handle(GetVisibleAnnouncementsQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return (await repo.ListVisibleAsync(now, ct)).Select(a => AnnouncementDto.From(a, now)).ToList();
    }
}

/// <param name="SendEmail">Envia aos administradores ativos das corretoras ativas e em teste.</param>
public sealed record CreateAnnouncementCommand(string Title, string Body, bool ShowInApp, DateTimeOffset? ShowUntil, bool SendEmail)
    : ICommand<Result<AnnouncementDto>>;

public sealed class CreateAnnouncementHandler(
    IAnnouncementRepository repo, IPlatformQueries queries, ITenantRepository tenants, IEmailSender email, IActorContext actor, AuditLog audit,
    IUnitOfWork uow, TimeProvider time, ILogger<CreateAnnouncementHandler> logger) : ICommandHandler<CreateAnnouncementCommand, Result<AnnouncementDto>>
{
    public async ValueTask<Result<AnnouncementDto>> Handle(CreateAnnouncementCommand c, CancellationToken ct)
    {
        if (!c.ShowInApp && !c.SendEmail)
        {
            return Error.Validation("Announcement.NoChannel", "Escolha mostrar no sistema e/ou enviar por e-mail.");
        }

        var created = Announcement.Create(c.Title, c.Body, c.ShowInApp, c.ShowUntil, actor.Email);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var a = created.Value;
        if (c.SendEmail)
        {
            if (!email.IsConfigured)
            {
                return Error.Validation("Announcement.EmailNotConfigured", "O SMTP não está configurado: desmarque o e-mail ou configure o .env.");
            }

            var live = (await tenants.ListAsync(ct)).Where(t => t.Status != TenantStatus.Suspended).Select(t => t.Id).ToHashSet();
            var to = (await queries.AdminContactsAsync(ct)).Where(x => live.Contains(x.TenantId)).Select(x => x.Email).Distinct().ToList();
            if (to.Count > 0)
            {
                var html = "<p>" + string.Join("</p><p>", System.Net.WebUtility.HtmlEncode(a.Body).Split('\n', StringSplitOptions.RemoveEmptyEntries)) + "</p>"
                           + "<p style=\"color:#667\">— Equipe Vitta</p>";
                try
                {
                    await email.SendAsync(new EmailMessage(to, a.Title, html, a.Body + "\n\n— Equipe Vitta"), ct);
                    a.MarkEmailed(to.Count);
                }
                catch (EmailSendException ex)
                {
                    logger.LogWarning(ex, "Falha ao enviar comunicado");
                    return Error.Validation("Announcement.SendFailed", $"O servidor de e-mail recusou: {ex.Message}");
                }
            }
        }

        repo.Add(a);
        audit.Write("announcement.create", null, $"{a.Title} · e-mails: {a.EmailsSent} · no sistema: {(a.ShowInApp ? "sim" : "não")}");
        await uow.SaveChangesAsync(ct);
        return AnnouncementDto.From(a, time.GetUtcNow());
    }
}

public sealed record HideAnnouncementCommand(Guid Id) : ICommand<Result>;

public sealed class HideAnnouncementHandler(IAnnouncementRepository repo, AuditLog audit, IUnitOfWork uow) : ICommandHandler<HideAnnouncementCommand, Result>
{
    public async ValueTask<Result> Handle(HideAnnouncementCommand c, CancellationToken ct)
    {
        if (await repo.GetByIdAsync(c.Id, ct) is not { } a)
        {
            return Error.NotFound("Announcement.NotFound", "Comunicado não encontrado.");
        }

        a.Hide();
        audit.Write("announcement.hide", null, a.Title);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Auditoria ----------

public sealed record GetAuditLogQuery(Guid? TenantId) : IQuery<IReadOnlyList<AuditEntryDto>>;

public sealed class GetAuditLogHandler(IAuditRepository audit, ITenantRepository tenants) : IQueryHandler<GetAuditLogQuery, IReadOnlyList<AuditEntryDto>>
{
    public async ValueTask<IReadOnlyList<AuditEntryDto>> Handle(GetAuditLogQuery q, CancellationToken ct)
    {
        var names = (await tenants.ListAsync(ct)).ToDictionary(t => t.Id, t => t.Name);
        return (await audit.ListAsync(q.TenantId, 200, ct))
            .Select(a => new AuditEntryDto(a.Id, a.CreatedAt, a.ActorEmail, a.Action, a.TenantId,
                a.TenantId is { } id ? names.GetValueOrDefault(id) : null, a.Details)).ToList();
    }
}
