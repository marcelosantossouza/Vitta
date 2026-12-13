using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Platform;
using Vitta.Application.Features.Site;
using Vitta.Domain.Common;
using Vitta.Domain.Settings;

namespace Vitta.Application.Features.Settings;

// Marca da corretora (#23): cor e logo no site e no topo do menu. O Vitta continua como marca de fundo.

/// <param name="Color">Cor da marca (#rrggbb).</param>
/// <param name="LogoVersion">Muda quando o logo muda (vai na URL); nulo = sem logo.</param>
/// <param name="Chosen">A corretora ja escolheu (falso = o primeiro acesso do administrador pergunta).</param>
public sealed record BrandDto(
    string Color, string? LogoVersion, bool Chosen, IReadOnlyList<BrandColorOption> Suggestions, string VittaColor,
    double MinContrast, double GoodContrast);

public sealed record GetBrandQuery : IQuery<BrandDto>;

public sealed class GetBrandHandler(IBrokerSiteRepository sites, ISiteImageRepository images) : IQueryHandler<GetBrandQuery, BrandDto>
{
    public async ValueTask<BrandDto> Handle(GetBrandQuery q, CancellationToken ct)
    {
        var site = await sites.GetAsync(ct);
        var versions = await images.VersionsAsync(ct);
        return new BrandDto(site?.AccentColor ?? BrokerSite.DefaultAccent,
            versions.TryGetValue("logo", out var at) ? at.ToUnixTimeSeconds().ToString() : null,
            site?.BrandChosenAt is not null, BrandColors.Suggestions, BrandColors.VittaGreen, BrandColors.MinContrast, BrandColors.GoodContrast);
    }
}

/// <summary>Salva a cor da marca. Keep = "agora nao" (mantem a cor atual e para de perguntar).</summary>
public sealed record SaveBrandCommand(string? Color, bool Keep = false) : ICommand<Result>;

public sealed class SaveBrandHandler(IBrokerSiteRepository sites, TimeProvider time, IUnitOfWork uow) : ICommandHandler<SaveBrandCommand, Result>
{
    public async ValueTask<Result> Handle(SaveBrandCommand c, CancellationToken ct)
    {
        var current = await sites.GetAsync(ct);
        var site = current ?? BrokerSite.CreateDefault();
        if (c.Keep)
        {
            site.KeepBrand(time.GetUtcNow());
        }
        else if (site.SetBrand(c.Color, time.GetUtcNow()) is { IsFailure: true } failed)
        {
            return failed;
        }

        if (current is null)
        {
            sites.Add(site);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Pela area da Vitta ----------

public sealed record SetTenantBrandCommand(Guid TenantId, string Color) : ICommand<Result>;

public sealed class SetTenantBrandHandler(ITenantRepository tenants, ITenantContext tenant, ISender sender, AuditLog audit)
    : ICommandHandler<SetTenantBrandCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantBrandCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.TenantId, ct) is null)
        {
            return Domain.Tenants.TenantErrors.NotFound(c.TenantId);
        }

        tenant.Use(c.TenantId);
        audit.Write("tenant.brand", c.TenantId, c.Color);
        var result = await sender.Send(new SaveBrandCommand(c.Color), ct);
        tenant.Use(null);
        return result;
    }
}

/// <summary>Logo da corretora enviado pela equipe da Vitta (nulo = remover).</summary>
public sealed record SetTenantLogoCommand(Guid TenantId, byte[]? Data) : ICommand<Result>;

public sealed class SetTenantLogoHandler(ITenantRepository tenants, ITenantContext tenant, ISender sender, AuditLog audit)
    : ICommandHandler<SetTenantLogoCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantLogoCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.TenantId, ct) is null)
        {
            return Domain.Tenants.TenantErrors.NotFound(c.TenantId);
        }

        tenant.Use(c.TenantId);
        audit.Write("tenant.logo", c.TenantId, c.Data is null ? "removido" : "enviado");
        var result = await sender.Send(new SaveSiteImageCommand("logo", c.Data), ct);
        tenant.Use(null);
        return result;
    }
}

/// <summary>Logo de uma corretora para a area da Vitta.</summary>
public sealed record GetTenantLogoQuery(Guid TenantId) : IQuery<SiteImageDto?>;

public sealed class GetTenantLogoHandler(ITenantContext tenant, ISender sender) : IQueryHandler<GetTenantLogoQuery, SiteImageDto?>
{
    public async ValueTask<SiteImageDto?> Handle(GetTenantLogoQuery q, CancellationToken ct)
    {
        tenant.Use(q.TenantId);
        var image = await sender.Send(new GetSiteImageQuery("logo"), ct);
        tenant.Use(null);
        return image;
    }
}
