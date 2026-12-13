using System.Text.Json;
using System.Text.Json.Serialization;
using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Common;
using Vitta.Application.Features.Settings;
using Vitta.Domain.Common;
using Vitta.Domain.Portfolio;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Portfolio.Analytics;

public interface IPortfolioAnalysisRepository
{
    Task<PortfolioAnalysis?> GetByIdAsync(Guid id, CancellationToken ct = default);
    /// <summary>Com tracking, para registrar um novo envio.</summary>
    Task<PortfolioAnalysis?> GetForUpdateAsync(Guid id, CancellationToken ct = default);
    Task<PortfolioAnalysis?> LatestAsync(CancellationToken ct = default);
    /// <summary>Mais recentes primeiro (sem tracking).</summary>
    Task<IReadOnlyList<PortfolioAnalysis>> ListAsync(int take, CancellationToken ct = default);
    void Add(PortfolioAnalysis analysis);
}

/// <summary>Ultima alteracao da carteira: importacao, ocorrencia ou apolice (nula = nenhuma importacao ainda).</summary>
public interface IPortfolioChangeClock
{
    Task<DateTimeOffset?> LastChangeAsync(CancellationToken ct = default);
}

/// <summary>Quando a analise sai sozinha.</summary>
public static class PortfolioAnalysisSchedule
{
    /// <summary>Junta as mudancas: so envia depois deste tempo sem nenhuma nova.</summary>
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMinutes(30);
    /// <summary>Semanal: segunda-feira a partir das 8h (Brasilia).</summary>
    public static readonly TimeOnly WeeklyAt = new(8, 0);
    /// <summary>Sem analise anterior, so mudancas recentes contam (evita disparar por dados antigos na estreia).</summary>
    public static readonly TimeSpan FirstRunWindow = TimeSpan.FromDays(7);

    /// <param name="now">Agora (UTC).</param>
    /// <param name="localNow">Agora no horario de Brasilia.</param>
    /// <param name="lastChange">Ultima alteracao da carteira (nula = sem importacao: nao analisa).</param>
    /// <param name="lastAnalysisAt">Quando saiu a ultima analise.</param>
    /// <param name="lastAnalysisDataAt">Ultima alteracao que a ultima analise ja considerou.</param>
    /// <param name="frequency">Do plano: mensal = so no dia 1 (sem envio por mudancas); semanal = segunda + mudancas.</param>
    public static AnalysisTrigger? Decide(
        DateTimeOffset now, DateTime localNow, DateTimeOffset? lastChange, DateTimeOffset? lastAnalysisAt, DateTimeOffset? lastAnalysisDataAt,
        Domain.Platform.AnalysisFrequency frequency = Domain.Platform.AnalysisFrequency.Weekly)
    {
        if (lastChange is not { } changed)
        {
            return null;
        }

        if (frequency == Domain.Platform.AnalysisFrequency.Monthly)
        {
            var firstAt = new DateTime(localNow.Year, localNow.Month, 1).Add(WeeklyAt.ToTimeSpan());
            var monthStartUtc = now - (localNow - firstAt);
            return localNow >= firstAt && (lastAnalysisAt is null || lastAnalysisAt < monthStartUtc) ? AnalysisTrigger.Monthly : null;
        }

        var daysSinceMonday = ((int)localNow.DayOfWeek + 6) % 7;
        var mondayAt = localNow.Date.AddDays(-daysSinceMonday).Add(WeeklyAt.ToTimeSpan());
        var weeklyStartUtc = now - (localNow - mondayAt);
        if (localNow >= mondayAt && (lastAnalysisAt is null || lastAnalysisAt < weeklyStartUtc))
        {
            return AnalysisTrigger.Weekly;
        }

        var seen = lastAnalysisDataAt ?? now - FirstRunWindow;
        return changed > seen && now - changed >= QuietPeriod ? AnalysisTrigger.Changes : null;
    }
}

public sealed record PortfolioAnalysisListItemDto(
    Guid Id, DateTimeOffset CreatedAt, AnalysisTrigger Trigger, DateOnly ReferenceMonth, string? Summary, string? Model, string? AiError,
    AnalysisEmailStatus EmailStatus, string? RequestedByName);

public sealed record PortfolioAnalysisDto(
    Guid Id, DateTimeOffset CreatedAt, AnalysisTrigger Trigger, DateOnly ReferenceMonth, string? Summary, IReadOnlyList<string> Highlights,
    IReadOnlyList<string> Attention, string? Model, string? AiError, AnalysisEmailStatus EmailStatus, IReadOnlyList<string> Recipients,
    string? EmailError, string? RequestedByName, PortfolioMetricsDto? Metrics)
{
    public static PortfolioAnalysisDto From(PortfolioAnalysis a) => new(
        a.Id, a.CreatedAt, a.Trigger, a.ReferenceMonth, a.Summary, a.HighlightList, a.AttentionList, a.Model, a.AiError, a.EmailStatus,
        (a.Recipients ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries), a.EmailError, a.RequestedByName,
        PortfolioMetricsJson.Read(a.MetricsJson));
}

public static class PortfolioMetricsJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static string Write(PortfolioMetricsDto metrics) => JsonSerializer.Serialize(metrics, Options);

    public static PortfolioMetricsDto? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<PortfolioMetricsDto>(json, Options);
        }
        catch (JsonException)
        {
            return null; // formato antigo: a tela mostra so o texto
        }
    }
}

public static class PortfolioAnalysisErrors
{
    public static readonly Error NoData = Error.Validation("Analysis.NoData", "Importe a carteira de pelo menos um mês para gerar a análise.");
    public static readonly Error NotFound = Error.NotFound("Analysis.NotFound", "Análise não encontrada.");
    public static readonly Error NoRecipients = Error.Validation("Analysis.NoRecipients", "Escolha pelo menos um destinatário.");
    public static Error InvalidEmail(string email) => Error.Validation("Analysis.InvalidEmail", $"E-mail inválido: {email}");
}

// ---------- Consultar ----------

public sealed record GetPortfolioAnalysesQuery : IQuery<IReadOnlyList<PortfolioAnalysisListItemDto>>;

public sealed class GetPortfolioAnalysesHandler(IPortfolioAnalysisRepository analyses) : IQueryHandler<GetPortfolioAnalysesQuery, IReadOnlyList<PortfolioAnalysisListItemDto>>
{
    public async ValueTask<IReadOnlyList<PortfolioAnalysisListItemDto>> Handle(GetPortfolioAnalysesQuery q, CancellationToken ct) =>
        (await analyses.ListAsync(50, ct))
            .Select(a => new PortfolioAnalysisListItemDto(a.Id, a.CreatedAt, a.Trigger, a.ReferenceMonth, a.Summary, a.Model, a.AiError, a.EmailStatus, a.RequestedByName))
            .ToList();
}

public sealed record GetPortfolioAnalysisQuery(Guid Id) : IQuery<Result<PortfolioAnalysisDto>>;

public sealed class GetPortfolioAnalysisHandler(IPortfolioAnalysisRepository analyses) : IQueryHandler<GetPortfolioAnalysisQuery, Result<PortfolioAnalysisDto>>
{
    public async ValueTask<Result<PortfolioAnalysisDto>> Handle(GetPortfolioAnalysisQuery q, CancellationToken ct) =>
        await analyses.GetByIdAsync(q.Id, ct) is { } a ? PortfolioAnalysisDto.From(a) : PortfolioAnalysisErrors.NotFound;
}

// ---------- Gerar ----------

/// <param name="SendEmail">Envia aos administradores (o botao da tela pode gerar sem enviar).</param>
public sealed record GeneratePortfolioAnalysisCommand(AnalysisTrigger Trigger, bool SendEmail) : ICommand<Result<PortfolioAnalysisDto>>;

public sealed class GeneratePortfolioAnalysisHandler(
    IPortfolioAnalyticsSource source,
    IPortfolioChangeClock changes,
    IPortfolioAnalysisRepository analyses,
    IAiService ai,
    INotificationSettingsRepository notificationSettings,
    Platform.AiChoiceResolver aiChoice,
    Platform.ModuleGate modules,
    Platform.PlanGate plans,
    IEmailSender email,
    IUserRepository users,
    ITenantRepository tenants,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork uow,
    TimeProvider time,
    ILogger<GeneratePortfolioAnalysisHandler> logger) : ICommandHandler<GeneratePortfolioAnalysisCommand, Result<PortfolioAnalysisDto>>
{
    /// <summary>Meses da evolucao enviados no e-mail.</summary>
    public const int Months = 6;

    public async ValueTask<Result<PortfolioAnalysisDto>> Handle(GeneratePortfolioAnalysisCommand c, CancellationToken ct)
    {
        if (await modules.EnsureAsync(Domain.Tenants.TenantModule.PortfolioAi, ct) is { IsFailure: true } gate)
        {
            return gate.Error;
        }

        // Plano com analise mensal: uma por mes (a automatica do dia 1 ou uma manual).
        if (c.Trigger == AnalysisTrigger.Manual && await plans.AnalysisFrequencyAsync(ct) == Domain.Platform.AnalysisFrequency.Monthly
            && await analyses.LatestAsync(ct) is { } previous)
        {
            var local = time.LocalNow();
            var prevLocal = Common.AppClock.ToBrazil(previous.CreatedAt);
            if (prevLocal.Year == local.Year && prevLocal.Month == local.Month)
            {
                return Error.Forbidden("Plan.MonthlyAnalysis",
                    $"Seu plano inclui uma análise por mês e a deste mês já foi feita. A próxima sai em 01/{local.AddMonths(1):MM/yyyy}. Para análises semanais, passe para um plano maior em Meu plano.");
            }
        }

        var today = time.Today();
        var metrics = PortfolioMetricsCalculator.Compute(await source.LoadAsync(ct), null, Months, today);
        if (!metrics.HasData)
        {
            return PortfolioAnalysisErrors.NoData;
        }

        var requestedBy = currentUser.UserId is { } uid ? (await users.GetByIdAsync(uid, ct))?.Name : null;
        var brokerName = tenant.TenantId is { } tid ? (await tenants.GetByIdAsync(tid, ct))?.Name ?? "Corretora" : "Corretora";
        var analysis = PortfolioAnalysis.Create(c.Trigger, metrics.CurrentMonth!.Value, PortfolioMetricsJson.Write(metrics),
            await changes.LastChangeAsync(ct) ?? time.GetUtcNow(), requestedBy);

        try
        {
            var result = await ai.AnalyzePortfolioAsync(
                new PortfolioAnalysisRequest(brokerName, PortfolioAnalysisFacts.Build(metrics, today), await aiChoice.ResolveAsync(ct)), ct);
            analysis.SetCommentary(result.Summary, result.Highlights, result.Attention, result.Model);
        }
        catch (AiUnavailableException ex)
        {
            // Sem IA o e-mail sai com os numeros (que sao do sistema).
            logger.LogWarning(ex, "Analise da carteira sem comentario da IA");
            analysis.SetAiFailure(ex.Message);
        }

        if (c.SendEmail)
        {
            await SendAsync(analysis, metrics, brokerName, ct);
        }

        analyses.Add(analysis);
        await uow.SaveChangesAsync(ct);
        return PortfolioAnalysisDto.From(analysis);
    }

    private async Task SendAsync(PortfolioAnalysis analysis, PortfolioMetricsDto metrics, string brokerName, CancellationToken ct) =>
        // So administradores da corretora (a analise traz valores de comissao).
        await PortfolioAnalysisDelivery.SendAsync(email, logger, analysis, metrics, brokerName, await PortfolioAnalysisDelivery.AdminEmailsAsync(users, ct), ct,
            (await notificationSettings.GetAsync(ct))?.ReplyTo);
}

/// <summary>Envio por e-mail de uma analise (automatico ou pelo botao), registrando status e destinatarios.</summary>
public static class PortfolioAnalysisDelivery
{
    private static readonly System.Text.RegularExpressions.Regex EmailPattern = new(@"^[^\s@<>;,]+@[^\s@<>;,]+\.[^\s@<>;,]+$");

    public static bool IsEmail(string value) => EmailPattern.IsMatch(value);

    public static async Task<List<string>> AdminEmailsAsync(IUserRepository users, CancellationToken ct) =>
        (await users.ListAsync(ct))
            .Where(u => u is { IsActive: true, Role: UserRole.Admin } && !string.IsNullOrWhiteSpace(u.Email))
            .Select(u => u.Email.Trim().ToLowerInvariant()).Distinct().ToList();

    public static async Task SendAsync(
        IEmailSender email, ILogger logger, PortfolioAnalysis analysis, PortfolioMetricsDto metrics, string brokerName, IReadOnlyList<string> recipients,
        CancellationToken ct, string? replyTo = null)
    {
        if (recipients.Count == 0)
        {
            analysis.SetEmail(AnalysisEmailStatus.NoRecipients, recipients);
            return;
        }

        if (!email.IsConfigured)
        {
            analysis.SetEmail(AnalysisEmailStatus.EmailNotConfigured, recipients);
            return;
        }

        try
        {
            await email.SendAsync(PortfolioAnalysisEmail.Build(recipients, brokerName, analysis, metrics, email.AppUrl) with { ReplyTo = replyTo }, ct);
            analysis.SetEmail(AnalysisEmailStatus.Sent, recipients);
        }
        catch (EmailSendException ex)
        {
            logger.LogWarning(ex, "Falha ao enviar a analise da carteira");
            analysis.SetEmail(AnalysisEmailStatus.Failed, recipients, ex.Message);
        }
    }
}

// ---------- Enviar de novo (botao) ----------

/// <summary>Envia agora uma analise ja gerada: aos administradores e/ou a outros e-mails escolhidos na tela.</summary>
public sealed record SendPortfolioAnalysisCommand(Guid Id, bool ToAdmins, IReadOnlyList<string>? ExtraRecipients) : ICommand<Result<PortfolioAnalysisDto>>;

public sealed class SendPortfolioAnalysisHandler(
    IPortfolioAnalysisRepository analyses,
    IEmailSender email,
    IUserRepository users,
    ITenantRepository tenants,
    ITenantContext tenant,
    INotificationSettingsRepository notificationSettings,
    IUnitOfWork uow,
    ILogger<SendPortfolioAnalysisHandler> logger) : ICommandHandler<SendPortfolioAnalysisCommand, Result<PortfolioAnalysisDto>>
{
    public async ValueTask<Result<PortfolioAnalysisDto>> Handle(SendPortfolioAnalysisCommand c, CancellationToken ct)
    {
        var extras = (c.ExtraRecipients ?? []).Select(e => e.Trim().ToLowerInvariant()).Where(e => e.Length > 0).ToList();
        if (extras.FirstOrDefault(e => !PortfolioAnalysisDelivery.IsEmail(e)) is { } invalid)
        {
            return PortfolioAnalysisErrors.InvalidEmail(invalid);
        }

        var recipients = (c.ToAdmins ? await PortfolioAnalysisDelivery.AdminEmailsAsync(users, ct) : []).Concat(extras).Distinct().ToList();
        if (recipients.Count == 0)
        {
            return PortfolioAnalysisErrors.NoRecipients;
        }

        if (await analyses.GetForUpdateAsync(c.Id, ct) is not { } analysis || PortfolioMetricsJson.Read(analysis.MetricsJson) is not { } metrics)
        {
            return PortfolioAnalysisErrors.NotFound;
        }

        var brokerName = tenant.TenantId is { } tid ? (await tenants.GetByIdAsync(tid, ct))?.Name ?? "Corretora" : "Corretora";
        await PortfolioAnalysisDelivery.SendAsync(email, logger, analysis, metrics, brokerName, recipients, ct, (await notificationSettings.GetAsync(ct))?.ReplyTo);
        await uow.SaveChangesAsync(ct);
        return PortfolioAnalysisDto.From(analysis);
    }
}

/// <summary>Chamado pelo agendador a cada minuto, por corretora: decide se e hora (semanal ou depois de mudancas) e gera.</summary>
public sealed record RunScheduledPortfolioAnalysisCommand : ICommand<Result<bool>>;

public sealed class RunScheduledPortfolioAnalysisHandler(
    INotificationSettingsRepository settings, IPortfolioChangeClock changes, IPortfolioAnalysisRepository analyses, ISender sender, TimeProvider time,
    Platform.ModuleGate modules, Platform.PlanGate plans)
    : ICommandHandler<RunScheduledPortfolioAnalysisCommand, Result<bool>>
{
    public async ValueTask<Result<bool>> Handle(RunScheduledPortfolioAnalysisCommand c, CancellationToken ct)
    {
        // Sem o modulo (fora do plano): o agendador simplesmente nao gera.
        if (!await modules.HasAsync(Domain.Tenants.TenantModule.PortfolioAi, ct) || await settings.GetAsync(ct) is { AnalysisEmailEnabled: false })
        {
            return false;
        }

        var last = await analyses.LatestAsync(ct);
        var trigger = PortfolioAnalysisSchedule.Decide(time.GetUtcNow(), time.LocalNow(), await changes.LastChangeAsync(ct), last?.CreatedAt, last?.DataChangedAt,
            await plans.AnalysisFrequencyAsync(ct));
        if (trigger is null)
        {
            return false;
        }

        var result = await sender.Send(new GeneratePortfolioAnalysisCommand(trigger.Value, SendEmail: true), ct);
        return result.IsSuccess ? true : result.Error;
    }
}
