using Vitta.Domain.Common;
using Vitta.Domain.Settings;

namespace Vitta.Domain.Platform;

/// <summary>
/// Configuracoes da Vitta (uma linha so, sem corretora): IA padrao, nome de exibicao do e-mail e estado das redes.
/// Segredos (chaves, senhas) nunca ficam aqui: vivem so no .env do servidor.
/// </summary>
public sealed class PlatformSettings : AggregateRoot
{
    public static readonly Guid SingletonId = Guid.Parse("0199a000-0000-7000-8000-00000000f001");

    private PlatformSettings() { } // EF

    public static PlatformSettings CreateDefault() => new() { Id = SingletonId };

    /// <summary>IA padrao de todas as corretoras. Nulo = padrao do servico de IA (provedor que tiver chave).</summary>
    public AiProvider? AiProvider { get; private set; }
    public string? AiModel { get; private set; }
    public string? AiEffort { get; private set; }

    /// <summary>Nome que aparece como remetente ("Vitta"). Nulo = o do .env.</summary>
    public string? EmailFromName { get; private set; }

    /// <summary>Redes em modo simulado (nada sai de verdade). Nulo = o do .env (Social__DryRun).</summary>
    public bool? SocialSimulated { get; private set; }

    /// <summary>App da Meta: "development" (so testadores) ou "live".</summary>
    public string? MetaAppMode { get; private set; }

    /// <summary>Anotacao livre sobre a revisao da Meta / verificacao do Google (ex.: "enviado em 10/12").</summary>
    public string? SocialNotes { get; private set; }

    /// <summary>Planos e regras comerciais (nulo = os padroes de <see cref="PlanCatalog.Default"/>).</summary>
    public PlanCatalog? PlanCatalog { get; private set; }

    public PlanCatalog Plans => PlanCatalog ?? Platform.PlanCatalog.Default;

    /// <summary>Regras da cobranca (nulo = <see cref="BillingSettings.Default"/>).</summary>
    public BillingSettings? BillingSettings { get; private set; }

    public BillingSettings Billing => BillingSettings ?? Platform.BillingSettings.Default;

    public Result SetBilling(BillingSettings settings)
    {
        var normalized = settings.Normalized();
        var valid = normalized.Validate();
        if (valid.IsFailure)
        {
            return valid;
        }

        BillingSettings = normalized;
        Touch();
        return Result.Success();
    }

    public Result SetPlans(PlanCatalog catalog)
    {
        var normalized = catalog.Normalized();
        var valid = normalized.Validate();
        if (valid.IsFailure)
        {
            return valid;
        }

        PlanCatalog = normalized;
        Touch();
        return Result.Success();
    }

    public Result SetAi(AiProvider? provider, string? model, string? effort)
    {
        if (provider is null)
        {
            AiProvider = null;
            AiModel = null;
            AiEffort = null;
            Touch();
            return Result.Success();
        }

        var check = AiSettings.Create(provider.Value, model ?? string.Empty, effort ?? string.Empty);
        if (check.IsFailure)
        {
            return check.Error;
        }

        AiProvider = check.Value.Provider;
        AiModel = check.Value.Model;
        AiEffort = check.Value.Effort;
        Touch();
        return Result.Success();
    }

    public Result SetEmailFromName(string? name)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.Length > 80)
        {
            return Error.Validation("Platform.InvalidFromName", "Nome de exibição com até 80 caracteres.");
        }

        EmailFromName = n.Length == 0 ? null : n;
        Touch();
        return Result.Success();
    }

    public Result SetSocial(bool? simulated, string? metaAppMode, string? notes)
    {
        var mode = (metaAppMode ?? string.Empty).Trim().ToLowerInvariant();
        if (mode.Length > 0 && mode is not ("development" or "live"))
        {
            return Error.Validation("Platform.InvalidMetaMode", "Modo do app da Meta: development ou live.");
        }

        var n = (notes ?? string.Empty).Trim();
        if (n.Length > 1000)
        {
            return Error.Validation("Platform.InvalidNotes", "Anotação com até 1000 caracteres.");
        }

        SocialSimulated = simulated;
        MetaAppMode = mode.Length == 0 ? null : mode;
        SocialNotes = n.Length == 0 ? null : n;
        Touch();
        return Result.Success();
    }
}
