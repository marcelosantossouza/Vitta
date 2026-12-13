using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Settings;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Platform;

/// <summary>Grava no registro de auditoria quem fez o que (o caso de uso salva junto com a propria mudanca).</summary>
public sealed class AuditLog(IAuditRepository audit, IActorContext actor, TimeProvider time)
{
    public void Write(string action, Guid? tenantId, string? details = null) =>
        audit.Add(AuditEntry.Create(actor.UserId, actor.Email, action, tenantId, details, time.GetUtcNow()));
}

/// <summary>
/// Qual IA usar num pedido da corretora atual: excecao da corretora (definida pela Vitta) → padrao da Vitta → nulo
/// (o servico de IA escolhe o provedor que tiver chave).
/// </summary>
public sealed class AiChoiceResolver(IAiSettingsRepository tenantOverride, IPlatformSettingsRepository platform)
{
    public async Task<LlmChoice?> ResolveAsync(CancellationToken ct = default)
    {
        if (await tenantOverride.GetAsync(ct) is { } own)
        {
            return own.ToChoice();
        }

        return await platform.GetAsync(ct) is { AiProvider: { } provider } p
            ? new LlmChoice(provider.ToId(), p.AiModel!, p.AiEffort!)
            : null;
    }
}

/// <summary>Recursos pagos: a API confere aqui antes de usar (nao basta esconder o botao).</summary>
public sealed class ModuleGate(ITenantContext tenant, ITenantRepository tenants, TimeProvider time)
{
    public async Task<bool> HasAsync(TenantModule module, CancellationToken ct = default) =>
        tenant.TenantId is { } id && await tenants.GetByIdAsync(id, ct) is { } t && Allows(t, module, time.GetUtcNow());

    public async Task<Result> EnsureAsync(TenantModule module, CancellationToken ct = default) =>
        await HasAsync(module, ct) ? Result.Success() : TenantModules.NotEnabled(module);

    /// <summary>Em teste gratis (dentro do prazo) tudo fica liberado; depois valem os modulos do plano.</summary>
    public static bool Allows(Tenant tenant, TenantModule module, DateTimeOffset now) => tenant.InTrial(now) || tenant.HasModule(module);

    public static IReadOnlyList<TenantModule> Enabled(Tenant tenant, DateTimeOffset now) => TenantModules.All.Where(m => Allows(tenant, m, now)).ToList();
}
