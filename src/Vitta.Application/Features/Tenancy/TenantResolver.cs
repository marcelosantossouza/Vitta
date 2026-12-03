using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Tenancy;

/// <param name="MatchedByHost">true quando o proprio endereco indica a corretora (a raiz "/" mostra a home dela).</param>
public sealed record TenantMatch(Guid TenantId, bool MatchedByHost);

/// <summary>
/// Descobre de qual corretora e uma pagina publica, pelo endereco acessado, nesta ordem:
/// 1) {slug}.{BaseDomain}; 2) dominio proprio cadastrado no site da corretora; 3) corretora de quem esta logado
/// (previa no painel); 4) corretora padrao (Tenancy:DefaultSlug) no dominio principal.
/// </summary>
public sealed class TenantResolver(ITenantRepository tenants, IBrokerSiteRepository sites, TenancyOptions options)
{
    public async Task<TenantMatch?> ResolveAsync(string? host, Guid? loggedTenantId, CancellationToken ct = default)
    {
        host = NormalizeHost(host);
        var baseDomain = NormalizeHost(options.BaseDomain);

        if (host.Length > 0 && baseDomain.Length > 0 && host.EndsWith("." + baseDomain, StringComparison.Ordinal))
        {
            var slug = host[..^(baseDomain.Length + 1)];
            // Subdominio da Vitta que nao e de nenhuma corretora: nao cai na padrao (seria a pagina errada).
            return !slug.Contains('.') && await tenants.GetBySlugAsync(slug, ct) is { IsActive: true } bySlug
                ? new TenantMatch(bySlug.Id, true)
                : null;
        }

        if (host.Length > 0 && await sites.FindTenantIdByHostAsync(host, ct) is { } byHost)
        {
            return new TenantMatch(byHost, true);
        }

        if (loggedTenantId is { } logged)
        {
            return new TenantMatch(logged, false);
        }

        var defaultSlug = Tenant.NormalizeSlug(options.DefaultSlug);
        return defaultSlug.Length > 0 && await tenants.GetBySlugAsync(defaultSlug, ct) is { IsActive: true } fallback
            ? new TenantMatch(fallback.Id, false)
            : null;
    }

    /// <summary>Dominio da Vitta (Tenancy:BaseDomain) normalizado; nulo se nao configurado.</summary>
    public string? BaseDomain => NormalizeHost(options.BaseDomain) is { Length: > 0 } b ? b : null;

    /// <summary>Endereco padrao da corretora (ex.: argleidson.usevitta.duckdns.org); nulo sem BaseDomain.</summary>
    public string? DefaultHostFor(string slug) =>
        NormalizeHost(options.BaseDomain) is { Length: > 0 } b ? $"{slug}.{b}" : null;

    /// <summary>
    /// O Caddy pergunta se pode emitir certificado para o endereco: subdominio de corretora ativa ou dominio
    /// proprio cadastrado por alguma corretora ativa.
    /// </summary>
    public async Task<bool> IsKnownHostAsync(string? host, CancellationToken ct = default)
    {
        host = NormalizeHost(host);
        if (host.Length == 0)
        {
            return false;
        }

        var baseDomain = NormalizeHost(options.BaseDomain);
        if (baseDomain.Length > 0 && host.EndsWith("." + baseDomain, StringComparison.Ordinal))
        {
            var slug = host[..^(baseDomain.Length + 1)];
            return !slug.Contains('.') && await tenants.GetBySlugAsync(slug, ct) is { IsActive: true };
        }

        return await sites.FindTenantIdByHostAsync(host, ct) is not null;
    }

    /// <summary>Sem porta, sem ponto final, minusculas.</summary>
    public static string NormalizeHost(string? host)
    {
        var h = (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
        var colon = h.LastIndexOf(':');
        return colon > 0 && !h.Contains(']') ? h[..colon] : h;
    }
}
