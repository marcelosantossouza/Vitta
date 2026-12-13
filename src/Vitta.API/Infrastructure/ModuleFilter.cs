using Vitta.Application.Features.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.API.Infrastructure;

/// <summary>
/// Recurso fora do plano da corretora: a API recusa com erro claro (403), mesmo que alguem chame direto.
/// Nas paginas publicas (<paramref name="publicPage"/>) responde 404, como se a pagina estivesse desligada.
/// </summary>
internal sealed class ModuleFilter(TenantModule module, bool publicPage = false) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var gate = context.HttpContext.RequestServices.GetRequiredService<ModuleGate>();
        var allowed = await gate.EnsureAsync(module, context.HttpContext.RequestAborted);
        if (allowed.IsFailure)
        {
            return publicPage ? Results.NotFound() : allowed.ToProblem();
        }

        return await next(context);
    }
}

internal static class ModuleFilterExtensions
{
    public static TBuilder RequireModule<TBuilder>(this TBuilder builder, TenantModule module, bool publicPage = false)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(new ModuleFilter(module, publicPage));
}

/// <summary>Grava o porte do mes (apolices ativas e usuarios) de cada corretora a cada 6 horas.</summary>
internal sealed class PlanUsageScheduler(IServiceScopeFactory scopes, ILogger<PlanUsageScheduler> logger, Application.Abstractions.Platform.IJobMonitor monitor)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<Mediator.ISender>().Send(new RecordPlanUsageCommand(), stoppingToken);
                logger.LogInformation("Porte do mes gravado para {Count} corretora(s)", n);
                monitor.Ran("plans", DateTimeOffset.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Erro ao gravar o porte das corretoras");
                monitor.Failed("plans", DateTimeOffset.UtcNow, ex.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
