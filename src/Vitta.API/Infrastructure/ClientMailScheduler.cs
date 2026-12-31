using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Notifications;

namespace Vitta.API.Infrastructure;

/// <summary>
/// A cada minuto, para cada corretora ativa, manda aos poucos os e-mails de aniversario, Natal e Ano Novo (#17). A regra
/// (horario, limites, quem recebe) fica em SendDueClientMailsHandler. Servidor de e-mail com problema: espera 30 min.
/// </summary>
internal sealed class ClientMailScheduler(IServiceScopeFactory scopes, ILogger<ClientMailScheduler> logger, Vitta.Application.Abstractions.Platform.IJobMonitor monitor) : BackgroundService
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
                monitor.Ran("client-mail", DateTimeOffset.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Erro no agendador dos e-mails a clientes");
                monitor.Failed("client-mail", DateTimeOffset.UtcNow, ex.Message);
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
                    var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SendDueClientMailsCommand(), stoppingToken);
                    if (result.IsFailure)
                    {
                        // Ex.: senha do SMTP errada. Nao insiste a cada minuto.
                        logger.LogWarning("E-mails a clientes da corretora {TenantId} parados: {Error}. Nova tentativa em 30 min.", tenantId, result.Error.Message);
                        monitor.Failed("client-mail", DateTimeOffset.UtcNow, $"Corretora {tenantId}: {result.Error.Message}");
                        pausedUntil[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Banco fora do ar, etc.: tenta de novo depois sem derrubar a API.
                    logger.LogError(ex, "Erro nos e-mails a clientes da corretora {TenantId}", tenantId);
                    monitor.Failed("client-mail", DateTimeOffset.UtcNow, ex.Message);
                    pausedUntil[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
                }
            }
        }
    }
}
