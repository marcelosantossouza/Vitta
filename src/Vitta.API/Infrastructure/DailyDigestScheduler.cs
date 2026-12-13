using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Notifications;

namespace Vitta.API.Infrastructure;

/// <summary>
/// A cada minuto pergunta, para cada corretora ativa, se esta na hora do e-mail diario dela (a regra fica em
/// NotificationSettings.IsDue). Leve de proposito: consultas curtas por minuto; o trabalho de verdade acontece
/// uma vez por dia. Uma corretora com falha (ex.: e-mail recusado) nao atrasa as outras.
/// </summary>
internal sealed class DailyDigestScheduler(IServiceScopeFactory scopes, ILogger<DailyDigestScheduler> logger, Vitta.Application.Abstractions.Platform.IJobMonitor monitor) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        var pausedUntil = new Dictionary<Guid, DateTimeOffset>();
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            IReadOnlyList<Guid> tenantIds;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                tenantIds = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListAsync(stoppingToken))
                    .Where(t => t.Status != Vitta.Domain.Tenants.TenantStatus.Suspended).Select(t => t.Id).ToList();
                monitor.Ran("digest", DateTimeOffset.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Erro no agendador do resumo diario");
                monitor.Failed("digest", DateTimeOffset.UtcNow, ex.Message);
                continue;
            }

            foreach (var tenantId in tenantIds)
            {
                if (pausedUntil.TryGetValue(tenantId, out var until) && DateTimeOffset.UtcNow < until)
                {
                    continue;
                }

                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
                    var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SendDailyDigestCommand(Scheduled: true), stoppingToken);
                    if (result.IsFailure)
                    {
                        // Ex.: senha do SMTP errada. Nao insiste a cada minuto.
                        logger.LogWarning("Resumo diario da corretora {TenantId} nao enviado: {Error}. Nova tentativa em 30 min.", tenantId, result.Error.Message);
                        monitor.Failed("digest", DateTimeOffset.UtcNow, $"Corretora {tenantId}: {result.Error.Message}");
                        pausedUntil[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Banco fora do ar, etc.: tenta de novo depois sem derrubar a API.
                    logger.LogError(ex, "Erro no resumo diario da corretora {TenantId}", tenantId);
                    monitor.Failed("digest", DateTimeOffset.UtcNow, ex.Message);
                    pausedUntil[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
                }
            }
        }
    }
}
