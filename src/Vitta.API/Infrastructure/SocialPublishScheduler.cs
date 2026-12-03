using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Social;

namespace Vitta.API.Infrastructure;

/// <summary>
/// A cada minuto, para cada corretora ativa: publica os posts aprovados que chegaram na hora (com novas tentativas
/// automaticas), expira rascunhos vencidos e, uma vez por dia, gera rascunhos se a geracao automatica estiver ligada.
/// Uma corretora com falha nao atrasa as outras; a geracao automatica que falha (IA fora) espera 30 min.
/// </summary>
internal sealed class SocialPublishScheduler(IServiceScopeFactory scopes, ILogger<SocialPublishScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        var publishPausedUntil = new Dictionary<Guid, DateTimeOffset>();
        var generatePausedUntil = new Dictionary<Guid, DateTimeOffset>();
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            IReadOnlyList<Guid> tenantIds;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                tenantIds = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListAsync(stoppingToken))
                    .Where(t => t.IsActive).Select(t => t.Id).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Erro no agendador das redes sociais");
                continue;
            }

            foreach (var tenantId in tenantIds)
            {
                await RunAsync(tenantId, publishPausedUntil, "publicacao", new PublishDueSocialPostsCommand(), _ => true, stoppingToken);
                await RunAsync(tenantId, generatePausedUntil, "geracao automatica", new AutoGenerateSocialPostsCommand(), r => r.IsSuccess, stoppingToken);
            }
        }
    }

    private async Task RunAsync<TResponse>(Guid tenantId, Dictionary<Guid, DateTimeOffset> paused, string job, ICommand<TResponse> command,
        Func<TResponse, bool> succeeded, CancellationToken ct)
    {
        if (paused.TryGetValue(tenantId, out var until) && DateTimeOffset.UtcNow < until)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, ct);
            if (!succeeded(result))
            {
                logger.LogWarning("Redes sociais: {Job} da corretora {TenantId} falhou ({Result}). Nova tentativa em 30 min.", job, tenantId, result);
                paused[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Redes sociais: erro na {Job} da corretora {TenantId}", job, tenantId);
            paused[tenantId] = DateTimeOffset.UtcNow + RetryAfterFailure;
        }
    }
}
