using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Tenancy;
using Vitta.Domain.Settings;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

/// <param name="Logo">Bytes do logo do Site (nulo se nao tiver).</param>
/// <param name="ContactUrl">Pagina de contato (/simular) para o botao do Google e a IA citar.</param>
public sealed record SocialBrandInfo(SocialBrand Brand, byte[]? Logo, string? ContactUrl);

/// <summary>
/// Marca da corretora para a arte e o rodape, montada do que ela ja cadastrou: nome (pagina de captacao ou cadastro da
/// corretora), SUSEP, cor e Instagram (Site) e logo (imagem do Site).
/// </summary>
public sealed class SocialBrandService(
    ILeadCaptureSettingsRepository leadPage,
    IBrokerSiteRepository sites,
    ISiteImageRepository images,
    ITenantRepository tenants,
    ITenantContext tenant,
    TenantResolver resolver)
{
    public async Task<SocialBrandInfo> GetAsync(CancellationToken ct)
    {
        var lead = await leadPage.GetAsync(ct);
        var site = await sites.GetAsync(ct);
        var current = tenant.TenantId is { } id ? await tenants.GetByIdAsync(id, ct) : null;
        var logo = await images.GetAsync("logo", ct);

        var name = !string.IsNullOrWhiteSpace(lead?.BrokerName) ? lead!.BrokerName : current?.Name ?? "Corretora";
        var host = site?.Host ?? (current is null ? null : resolver.DefaultHostFor(current.Slug));
        var siteUrl = host is null ? null : $"https://{host}";
        var handle = InstagramHandle(site?.Instagram) ?? host;
        var brand = new SocialBrand(name, site?.Susep, site?.AccentColor ?? BrokerSite.DefaultAccent, handle, siteUrl);
        return new SocialBrandInfo(brand, logo?.Data, siteUrl is null ? null : $"{siteUrl}/simular");
    }

    /// <summary>"https://instagram.com/argcorretora/" vira "@argcorretora".</summary>
    internal static string? InstagramHandle(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var user = url.Trim().TrimEnd('/').Split('/').LastOrDefault()?.Split('?')[0].TrimStart('@');
        return string.IsNullOrEmpty(user) ? null : "@" + user;
    }
}
