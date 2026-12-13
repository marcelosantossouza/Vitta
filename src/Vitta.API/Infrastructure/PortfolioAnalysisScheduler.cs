using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Portfolio.Analytics;

namespace Vitta.API.Infrastructure;

/// <summary>
/// A cada minuto pergunta, para cada corretora ativa, se a analise da carteira deve sair (semanal ou depois de um
/// tempo sem mudancas; regra em PortfolioAnalysisSchedule). Falha de uma corretora nao atrasa as outras.
/// </summary>
internal sealed class PortfolioAnalysisScheduler(IServiceScopeFactory scopes, ILogger<PortfolioAnalysisScheduler> logger, Vitta.Application.Abstractions.Platform.IJobMonitor monitor) : BackgroundService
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
                monitor.Ran("analysis", DateTimeOffset.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Erro no agendador da analise da carteira");
                monitor.Failed("analysis", DateTimeOffset.UtcNow, ex.Message);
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
                    var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RunScheduledPortfolioAnalysisCommand(), stoppingToken);
                    if (result.IsFailure)
                    {
                        logger.LogWarning("Analise da carteira da corretora {TenantId} nao gerada: {Error}", tenantId, result.Error.Message);
                        monitor.Failed("analysis", DateTimeOffset.UtcNow, $"Corretora {tenantId}: {result.Error.Message}");
                        pausedUntil[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
                    }
                    else if (result.Value)
                    {
                        logger.LogInformation("Analise da carteira gerada para a corretora {TenantId}", tenantId);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Erro na analise da carteira da corretora {TenantId}", tenantId);
                    monitor.Failed("analysis", DateTimeOffset.UtcNow, ex.Message);
                    pausedUntil[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
                }
            }
        }
    }
}
