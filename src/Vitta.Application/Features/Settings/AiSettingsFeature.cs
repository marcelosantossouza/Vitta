using Mediator;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Common;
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
/// <param name="Enabled">Interruptor da corretora (#24), ligado por padrao.</param>
public sealed record TenantAiInfoDto(bool ServiceOnline, IReadOnlyList<TenantModuleDto> Modules, bool Enabled = true, DateTimeOffset? TurnedOffAt = null);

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
        return new TenantAiInfoDto(online, modules, t is not { AiTurnedOff: true }, t?.AiTurnedOffAt);
    }
}

/// <summary>A corretora liga ou desliga o uso da IA do Vitta (LGPD, #24). Fica na auditoria.</summary>
public sealed record SetTenantAiEnabledCommand(bool Enabled) : ICommand<Result>;

public sealed class SetTenantAiEnabledHandler(ITenantContext tenant, ITenantRepository tenants, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<SetTenantAiEnabledCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantAiEnabledCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id || await tenants.GetByIdAsync(id, ct) is not { } t)
        {
            return TenantErrors.NotFound(tenant.TenantId ?? Guid.Empty);
        }

        if (t.SetAi(c.Enabled, time.GetUtcNow()))
        {
            audit.Write(c.Enabled ? "ai.on" : "ai.off", id, c.Enabled ? "IA religada pela corretora" : "IA desligada pela corretora");
            await uow.SaveChangesAsync(ct);
        }

        return Result.Success();
    }
}
