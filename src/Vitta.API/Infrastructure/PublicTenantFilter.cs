using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Tenancy;

namespace Vitta.API.Infrastructure;

/// <summary>
/// Paginas publicas (sem login): descobre a corretora pelo endereco acessado antes de executar a rota.
/// Endereco que nao e de nenhuma corretora: 404.
/// </summary>
internal sealed class PublicTenantFilter(TenantResolver resolver, ITenantContext tenant) : IEndpointFilter
{
    private const string MatchKey = "vitta.tenant-match";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        // Atras do Caddy o Host original chega intacto (reverse_proxy preserva o cabecalho).
        var match = await resolver.ResolveAsync(http.Request.Host.Host, tenant.TenantId, http.RequestAborted);
        if (match is null)
        {
            return Results.NotFound();
        }

        tenant.Use(match.TenantId);
        http.Items[MatchKey] = match;
        return await next(context);
    }

    public static bool MatchedByHost(HttpContext http) => http.Items[MatchKey] is TenantMatch { MatchedByHost: true };
}
