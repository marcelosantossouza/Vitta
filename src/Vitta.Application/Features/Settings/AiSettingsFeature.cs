using Mediator;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Settings;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Settings;

internal static class AiSettingsMapping
{
    public static string ToId(this AiProvider provider) => provider.ToString().ToLowerInvariant();

    public static LlmChoice ToChoice(this AiSettings s) => new(s.Provider.ToId(), s.Model, s.Effort);
}

/// <param name="Enabled">Liberado para a corretora (no plano ou em teste gratis).</param>
public sealed record TenantModuleDto(TenantModule Module, string Label, bool Enabled);

/// <summary>O que a corretora ve: a IA e fornecida pela Vitta (provedor e modelo sao escolhidos pela equipe da Vitta).</summary>
public sealed record TenantAiInfoDto(bool ServiceOnline, IReadOnlyList<TenantModuleDto> Modules);

public sealed record GetAiSettingsQuery : IQuery<TenantAiInfoDto>;

public sealed class GetAiSettingsHandler(IAiService ai, ITenantContext tenant, ITenantRepository tenants) : IQueryHandler<GetAiSettingsQuery, TenantAiInfoDto>
{
    public async ValueTask<TenantAiInfoDto> Handle(GetAiSettingsQuery query, CancellationToken ct)
    {
        var t = tenant.TenantId is { } id ? await tenants.GetByIdAsync(id, ct) : null;
        bool online;
        try
        {
            online = await ai.IsHealthyAsync(ct);
        }
        catch (AiUnavailableException)
        {
            online = false;
        }

        var modules = TenantModules.All
            .Select(m => new TenantModuleDto(m, TenantModules.Label(m), t is not null && ModuleGate.Allows(t, m, DateTimeOffset.UtcNow))).ToList();
        return new TenantAiInfoDto(online, modules);
    }
}
