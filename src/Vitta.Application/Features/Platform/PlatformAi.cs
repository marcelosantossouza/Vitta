using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Ai;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Settings;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Settings;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Platform;

// IA da plataforma (area da Vitta): provedor/modelo/esforco padrao, excecao por corretora, teste e consumo.

public sealed record AiChoiceDto(string Provider, string Model, string Effort);

public sealed record TenantAiOverrideDto(Guid TenantId, string TenantName, AiChoiceDto Choice);

/// <param name="Default">Padrao salvo pela Vitta; nulo = o servico de IA escolhe o provedor que tiver chave.</param>
/// <param name="Effective">O que vale hoje para quem nao tem excecao (salvo ou do servico).</param>
public sealed record PlatformAiDto(
    AiChoiceDto? Default, AiChoiceDto? Effective, bool ServiceOnline, IReadOnlyList<AiProviderInfo> Providers,
    IReadOnlyList<TenantAiOverrideDto> Overrides);

public sealed record GetPlatformAiQuery : IQuery<PlatformAiDto>;

public sealed class GetPlatformAiHandler(IPlatformSettingsRepository platform, IAiService ai, ITenantRepository tenants, IPlatformAiQueries overrides)
    : IQueryHandler<GetPlatformAiQuery, PlatformAiDto>
{
    public async ValueTask<PlatformAiDto> Handle(GetPlatformAiQuery q, CancellationToken ct)
    {
        var saved = await platform.GetAsync(ct);
        AiProvidersInfo? info = null;
        try
        {
            info = await ai.GetProvidersAsync(ct);
        }
        catch (AiUnavailableException)
        {
            // Fora do ar: a tela avisa e ainda deixa salvar.
        }

        AiChoiceDto? def = saved is { AiProvider: { } p } ? new AiChoiceDto(p.ToId(), saved.AiModel!, saved.AiEffort!) : null;
        AiChoiceDto? effective = def;
        if (effective is null && info is not null)
        {
            var provider = info.Providers.FirstOrDefault(x => x.Id == info.DefaultProvider && x.Configured)
                           ?? info.Providers.FirstOrDefault(x => x.Configured)
                           ?? info.Providers.FirstOrDefault(x => x.Id == info.DefaultProvider);
            effective = provider is null ? null : new AiChoiceDto(provider.Id, provider.DefaultModel, info.DefaultEffort);
        }

        var names = (await tenants.ListAsync(ct)).ToDictionary(t => t.Id, t => t.Name);
        var list = (await overrides.ListOverridesAsync(ct))
            .Select(o => new TenantAiOverrideDto(o.TenantId, names.GetValueOrDefault(o.TenantId, "?"), new AiChoiceDto(o.Provider.ToId(), o.Model, o.Effort)))
            .OrderBy(o => o.TenantName).ToList();
        return new PlatformAiDto(def, effective, info is not null, info?.Providers ?? [], list);
    }
}

public sealed record TenantAiOverride(Guid TenantId, AiProvider Provider, string Model, string Effort);

/// <summary>Excecoes de IA de todas as corretoras (cruza corretoras: so a Vitta).</summary>
public interface IPlatformAiQueries
{
    Task<IReadOnlyList<TenantAiOverride>> ListOverridesAsync(CancellationToken ct = default);
}

// ---------- Salvar o padrao ----------

/// <param name="Provider">Nulo = volta ao padrao do servico de IA.</param>
public sealed record UpdatePlatformAiCommand(AiProvider? Provider, string? Model, string? Effort) : ICommand<Result>;

public sealed class UpdatePlatformAiHandler(IPlatformSettingsRepository platform, AuditLog audit, IUnitOfWork uow) : ICommandHandler<UpdatePlatformAiCommand, Result>
{
    public async ValueTask<Result> Handle(UpdatePlatformAiCommand c, CancellationToken ct)
    {
        var settings = await platform.GetAsync(ct);
        if (settings is null)
        {
            settings = PlatformSettings.CreateDefault();
            platform.Add(settings);
        }

        var result = settings.SetAi(c.Provider, c.Model, c.Effort);
        if (result.IsFailure)
        {
            return result;
        }

        audit.Write("ai.default", null, c.Provider is null ? "padrão do serviço" : $"{c.Provider.Value.ToId()} / {settings.AiModel} / {settings.AiEffort}");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Excecao por corretora ----------

/// <param name="Provider">Nulo = remove a excecao (a corretora volta ao padrao da Vitta).</param>
public sealed record SetTenantAiCommand(Guid TenantId, AiProvider? Provider, string? Model, string? Effort) : ICommand<Result>;

public sealed class SetTenantAiHandler(ITenantRepository tenants, ITenantContext tenant, IAiSettingsRepository settings, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<SetTenantAiCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantAiCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.TenantId, ct) is null)
        {
            return TenantErrors.NotFound(c.TenantId);
        }

        // A excecao e um dado da corretora: a gravacao acontece "dentro" dela.
        tenant.Use(c.TenantId);
        var current = await settings.GetAsync(ct);
        if (c.Provider is null)
        {
            if (current is not null)
            {
                settings.Remove(current);
            }
        }
        else if (current is null)
        {
            var created = AiSettings.Create(c.Provider.Value, c.Model ?? string.Empty, c.Effort ?? string.Empty);
            if (created.IsFailure)
            {
                return created.Error;
            }

            settings.Add(created.Value);
        }
        else
        {
            var updated = current.Update(c.Provider.Value, c.Model ?? string.Empty, c.Effort ?? string.Empty);
            if (updated.IsFailure)
            {
                return updated;
            }
        }

        audit.Write("ai.tenant", c.TenantId, c.Provider is null ? "removeu a exceção" : $"{c.Provider.Value.ToId()} / {c.Model} / {c.Effort}");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Testar ----------

public sealed record TestAiConnectionCommand(AiProvider Provider, string Model, string Effort) : ICommand<AiConnectionTest>;

internal sealed class TestAiConnectionValidator : AbstractValidator<TestAiConnectionCommand>
{
    public TestAiConnectionValidator()
    {
        RuleFor(x => x.Provider).IsInEnum().WithName("Provedor");
        RuleFor(x => x.Model).NotEmpty().MaximumLength(100).WithName("Modelo");
    }
}

public sealed class TestAiConnectionHandler(IAiService ai) : ICommandHandler<TestAiConnectionCommand, AiConnectionTest>
{
    public async ValueTask<AiConnectionTest> Handle(TestAiConnectionCommand c, CancellationToken ct)
    {
        var choice = new LlmChoice(c.Provider.ToId(), (c.Model ?? string.Empty).Trim(), (c.Effort ?? "medium").Trim().ToLowerInvariant());
        try
        {
            return await ai.TestConnectionAsync(choice, ct);
        }
        catch (AiUnavailableException)
        {
            return new AiConnectionTest(false, choice.Provider, choice.Model, null,
                "O serviço de IA (Vitta.AI) não respondeu. Confira se o contêiner \"ai\" está no ar.");
        }
    }
}

// ---------- Consumo ----------

/// <param name="Metric">"ai:social", "ai:portfolio", "ai:spreadsheet", "email".</param>
public sealed record UsageItemDto(string Metric, string Label, long Count, long InputTokens, long OutputTokens);

public sealed record TenantUsageDto(Guid? TenantId, string TenantName, long AiCalls, long InputTokens, long OutputTokens, long Emails, IReadOnlyList<UsageItemDto> Items);

/// <param name="Month">Primeiro dia do mes consultado.</param>
public sealed record UsageReportDto(DateOnly Month, IReadOnlyList<TenantUsageDto> Tenants, long AiCalls, long InputTokens, long OutputTokens, long Emails);

/// <param name="Month">Qualquer dia do mes; nulo = mes atual.</param>
public sealed record GetUsageReportQuery(DateOnly? Month) : IQuery<UsageReportDto>;

public sealed class GetUsageReportHandler(IPlatformQueries queries, ITenantRepository tenants, TimeProvider time) : IQueryHandler<GetUsageReportQuery, UsageReportDto>
{
    public async ValueTask<UsageReportDto> Handle(GetUsageReportQuery q, CancellationToken ct)
    {
        var day = q.Month ?? DateOnly.FromDateTime(Common.AppClock.ToBrazil(time.GetUtcNow()));
        var month = new DateOnly(day.Year, day.Month, 1);
        var rows = (await queries.UsageAsync(month, null, ct)).Where(r => r.Month == month).ToList();
        var names = (await tenants.ListAsync(ct)).ToDictionary(t => t.Id, t => t.Name);
        var list = rows.GroupBy(r => r.TenantId).Select(g => Summarize(g.Key, g.Key is { } id ? names.GetValueOrDefault(id, "?") : "Equipe Vitta", g))
            .OrderByDescending(t => t.InputTokens + t.OutputTokens).ThenByDescending(t => t.AiCalls).ToList();
        return new UsageReportDto(month, list, list.Sum(t => t.AiCalls), list.Sum(t => t.InputTokens), list.Sum(t => t.OutputTokens), list.Sum(t => t.Emails));
    }

    internal static TenantUsageDto Summarize(Guid? id, string name, IEnumerable<UsageRow> rows)
    {
        var items = rows.GroupBy(r => r.Metric)
            .Select(g => new UsageItemDto(g.Key, MetricLabel(g.Key), g.Sum(r => r.Count), g.Sum(r => r.InputTokens), g.Sum(r => r.OutputTokens)))
            .OrderBy(i => i.Metric).ToList();
        var ai = items.Where(i => i.Metric.StartsWith(UsageCounter.AiPrefix, StringComparison.Ordinal)).ToList();
        return new TenantUsageDto(id, name, ai.Sum(i => i.Count), ai.Sum(i => i.InputTokens), ai.Sum(i => i.OutputTokens),
            items.Where(i => i.Metric == UsageCounter.Email).Sum(i => i.Count), items);
    }

    public static string MetricLabel(string metric) => metric switch
    {
        UsageCounter.Email => "E-mails enviados",
        "ai:social" => "IA · redes sociais",
        "ai:portfolio" => "IA · análise da carteira",
        "ai:spreadsheet" => "IA · leitura de planilhas",
        "ai:test" => "IA · testes",
        _ => metric,
    };
}
