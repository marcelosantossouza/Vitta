using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Features.Auth;
using Vitta.Application.Features.Tenancy;
using Vitta.Domain.Common;
using Vitta.Domain.Settings;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Platform;

// Area da Vitta (superadmin): corretoras. O superadmin nao tem corretora; quando precisa mexer num dado dela
// (usuarios, site, excecao de IA), o caso de uso "entra" na corretora pelo ITenantContext e tudo continua isolado.

/// <param name="IdleDays">Dias desde o ultimo acesso de qualquer usuario (nulo = nunca entrou).</param>
public sealed record TenantListItemDto(
    Guid Id, string Name, string Slug, TenantStatus Status, bool IsActive, DateTimeOffset CreatedAt, int UserCount,
    DateTimeOffset? LastAccessAt, int? IdleDays, string? Domain, string? AdminName, string? AdminEmail, string? AdminPhone,
    IReadOnlyList<TenantModule> Modules, Domain.Platform.PlanTier? Plan = null, string? PlanName = null, DateTimeOffset? TrialEndsAt = null,
    int? TrialDaysLeft = null, bool PlanWarning = false, int ActivePolicies = 0, DateTimeOffset? CanceledAt = null, string? CancelReason = null,
    DateTimeOffset? AiTurnedOffAt = null);

public sealed record GetTenantsQuery : IQuery<IReadOnlyList<TenantListItemDto>>;

public sealed class GetTenantsHandler(
    ITenantRepository tenants, IPlatformQueries queries, IPlanUsageRepository usage, PlanCatalogProvider catalogs, TimeProvider time)
    : IQueryHandler<GetTenantsQuery, IReadOnlyList<TenantListItemDto>>
{
    public async ValueTask<IReadOnlyList<TenantListItemDto>> Handle(GetTenantsQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hosts = await queries.HostsAsync(ct);
        var admins = (await queries.AdminContactsAsync(ct)).GroupBy(a => a.TenantId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.IsPrimary).First());
        var catalog = await catalogs.GetAsync(ct);
        var counts = await queries.PlanCountsAsync(null, ct);
        var history = await usage.ListAsync(null, GetTenantPlanHandler.FromMonth(now), ct);
        var list = new List<TenantListItemDto>();
        foreach (var t in await tenants.ListAsync(ct))
        {
            var entity = await tenants.GetByIdAsync(t.Id, ct);
            var admin = admins.GetValueOrDefault(t.Id);
            var plan = entity is null ? null : PlanStatus.Build(entity, catalog, counts.GetValueOrDefault(t.Id) ?? new PlanCounts(0, 0), history, now);
            list.Add(new TenantListItemDto(t.Id, t.Name, t.Slug, t.Status, t.Status != TenantStatus.Suspended, t.CreatedAt, t.UserCount,
                t.LastAccessAt, t.LastAccessAt is { } at ? (int)(now - at).TotalDays : null, hosts.GetValueOrDefault(t.Id),
                admin?.Name, admin?.Email, admin?.Phone, entity?.Modules ?? [], plan?.Tier, plan?.Name, plan?.TrialEndsAt, plan?.TrialDaysLeft,
                plan?.Warning ?? false, plan?.ActivePolicies ?? 0, entity?.CanceledAt, entity?.CancelReason, entity?.AiTurnedOffAt));
        }

        return list;
    }
}

// ---------- Criar corretora + primeiro administrador ----------

/// <param name="AdminPassword">Senha provisoria: o administrador troca no primeiro acesso.</param>
/// <param name="BrandColor">Cor da marca escolhida no cadastro (nula = o administrador escolhe no primeiro acesso).</param>
public sealed record CreateTenantCommand(
    string Name, string Slug, string AdminName, string AdminEmail, string AdminPassword, TenantStatus? Status = null, string? BrandColor = null,
    Domain.Platform.PlanTier? Plan = null)
    : ICommand<Result<Guid>>;

internal sealed class CreateTenantValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120).WithName("Nome da corretora");
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(40).WithName("Endereço");
        RuleFor(x => x.AdminName).NotEmpty().MaximumLength(150).WithName("Nome do administrador");
        RuleFor(x => x.AdminEmail).NotEmpty().EmailAddress().MaximumLength(200).WithName("E-mail do administrador");
    }
}

public sealed class CreateTenantHandler(
    ITenantRepository tenants, IUserRepository users, IPasswordHasher hasher, AuditLog audit, ITenantContext context, IBrokerSiteRepository sites,
    PlanCatalogProvider catalogs, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<CreateTenantCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateTenantCommand c, CancellationToken ct)
    {
        var created = Tenant.Create(c.Name, c.Slug);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var tenant = created.Value;
        if (c.Status is { } status && tenant.SetStatus(status) is { IsFailure: true } invalid)
        {
            return invalid.Error;
        }

        if (await tenants.GetBySlugAsync(tenant.Slug, ct) is not null)
        {
            return TenantErrors.SlugAlreadyExists;
        }

        // Plano: o escolhido (padrao Media). Em teste gratis tudo fica liberado ate o fim do prazo.
        var catalog = await catalogs.GetAsync(ct);
        var tier = c.Plan is { } chosen && Enum.IsDefined(chosen) ? chosen : Domain.Platform.PlanTier.Medium;
        tenant.SetPlan(tier, Domain.Platform.BillingCycle.Monthly, catalog.Get(tier).Modules);
        if (tenant.Status == TenantStatus.Trial)
        {
            tenant.SetTrialEnd(time.GetUtcNow().AddDays(catalog.TrialDays));
        }

        var password = User.ValidatePassword(c.AdminPassword);
        if (password.IsFailure)
        {
            return password.Error;
        }

        var admin = User.Create(c.AdminName, c.AdminEmail, UserRole.Admin, tenant.Id);
        if (admin.IsFailure)
        {
            return admin.Error;
        }

        if (await users.GetByEmailAsync(admin.Value.Email, ct) is not null)
        {
            return UserErrors.EmailAlreadyExists;
        }

        BrokerSite? site = null;
        if (!string.IsNullOrWhiteSpace(c.BrandColor))
        {
            site = BrokerSite.CreateDefault();
            if (site.SetBrand(c.BrandColor, time.GetUtcNow()) is { IsFailure: true } badColor)
            {
                return badColor.Error;
            }
        }

        admin.Value.SetPasswordHash(hasher.Hash(admin.Value, c.AdminPassword), temporary: true);
        tenant.SetPrimaryAdmin(admin.Value.Id);
        tenants.Add(tenant);
        users.Add(admin.Value);
        audit.Write("tenant.create", tenant.Id, $"{tenant.Name} ({tenant.Slug}), admin {admin.Value.Email}");
        if (site is not null)
        {
            // O site (cor da marca) pertence a corretora nova: carimba com o id dela ao salvar.
            context.Use(tenant.Id);
            sites.Add(site);
        }

        await uow.SaveChangesAsync(ct);
        context.Use(null);
        return tenant.Id;
    }
}

// ---------- Card editavel ----------

/// <param name="Domain">Dominio proprio do site (vazio remove).</param>
/// <param name="PrimaryAdminUserId">Administrador principal (nulo = o primeiro admin ativo).</param>
/// <param name="Modules">Nulo = nao muda.</param>
public sealed record UpdateTenantCommand(
    Guid Id, string Name, string Slug, TenantStatus Status, string? Domain, Guid? PrimaryAdminUserId, IReadOnlyList<TenantModule>? Modules)
    : ICommand<Result>;

public sealed class UpdateTenantHandler(
    ITenantRepository tenants, ITenantContext tenant, IUserRepository users, IBrokerSiteRepository sites, TenantResolver resolver,
    AuditLog audit, PlanCatalogProvider catalogs, TimeProvider time, IUnitOfWork uow) : ICommandHandler<UpdateTenantCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateTenantCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.Id, ct) is not { } t)
        {
            return TenantErrors.NotFound(c.Id);
        }

        var changes = new List<string>();
        if (t.Name != (c.Name ?? string.Empty).Trim())
        {
            if (t.Rename(c.Name ?? string.Empty) is { IsFailure: true } r)
            {
                return r;
            }

            changes.Add($"nome: {t.Name}");
        }

        var slug = Tenant.NormalizeSlug(c.Slug);
        if (slug != t.Slug)
        {
            if (await tenants.GetBySlugAsync(slug, ct) is { } other && other.Id != t.Id)
            {
                return TenantErrors.SlugAlreadyExists;
            }

            if (t.ChangeSlug(slug) is { IsFailure: true } r)
            {
                return r;
            }

            changes.Add($"endereço: {slug}");
        }

        if (c.Status != t.Status)
        {
            if (t.SetStatus(c.Status) is { IsFailure: true } r)
            {
                return r;
            }

            changes.Add($"situação: {c.Status}");

            // Voltou para teste gratis sem prazo valendo: comeca um teste novo.
            if (c.Status == TenantStatus.Trial && (t.TrialEndsAt is null || t.TrialEndsAt <= time.GetUtcNow()))
            {
                t.SetTrialEnd(time.GetUtcNow().AddDays((await catalogs.GetAsync(ct)).TrialDays));
            }
        }

        if (c.Modules is { } modules && !modules.Order().SequenceEqual(t.Modules))
        {
            t.SetModules(modules);
            changes.Add($"módulos: {string.Join(", ", t.Modules)}");
        }

        // Dados da corretora (usuarios, site): daqui em diante "dentro" dela.
        tenant.Use(t.Id);
        if (c.PrimaryAdminUserId != t.PrimaryAdminUserId)
        {
            if (c.PrimaryAdminUserId is { } adminId
                && await users.GetByIdAsync(adminId, ct) is not { Role: UserRole.Admin, IsActive: true })
            {
                return Error.Validation("Tenant.InvalidPrimaryAdmin", "Escolha um administrador ativo da corretora.");
            }

            t.SetPrimaryAdmin(c.PrimaryAdminUserId);
            changes.Add("administrador principal");
        }

        var site = await sites.GetAsync(ct);
        var domain = BrokerSite.NormalizeHost(c.Domain);
        if (domain != site?.Host)
        {
            var target = site ?? BrokerSite.CreateDefault();
            if (target.SetHost(domain) is { IsFailure: true } r)
            {
                return r;
            }

            if (target.Host is { } host)
            {
                var own = resolver.DefaultHostFor(t.Slug);
                var vitta = resolver.BaseDomain;
                if ((vitta is not null && host.EndsWith("." + vitta, StringComparison.Ordinal) && host != own)
                    || await sites.HostUsedByAnotherTenantAsync(host, ct))
                {
                    return Site.UpdateSiteHandler.HostTaken;
                }
            }

            if (site is null)
            {
                sites.Add(target);
            }

            changes.Add($"domínio: {target.Host ?? "(nenhum)"}");
        }

        if (changes.Count > 0)
        {
            audit.Write("tenant.update", t.Id, string.Join("; ", changes));
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Ativar / suspender (atalho da lista) ----------

public sealed record SetTenantActiveCommand(Guid Id, bool Active) : ICommand<Result>;

public sealed class SetTenantActiveHandler(ITenantRepository tenants, AuditLog audit, IUnitOfWork uow) : ICommandHandler<SetTenantActiveCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantActiveCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.Id, ct) is not { } tenant)
        {
            return TenantErrors.NotFound(c.Id);
        }

        if (c.Active)
        {
            tenant.Activate();
        }
        else
        {
            tenant.Deactivate();
        }

        audit.Write(c.Active ? "tenant.activate" : "tenant.suspend", tenant.Id);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Detalhe ----------

public sealed record TenantUserDto(
    Guid Id, string Name, string Email, string? Phone, UserRole Role, bool IsActive, bool MustChangePassword, DateTimeOffset? LastLoginAt, bool IsPrimary);

public sealed record AuditEntryDto(Guid Id, DateTimeOffset At, string ActorEmail, string Action, Guid? TenantId, string? TenantName, string? Details);

/// <param name="DefaultHost">{slug}.dominio da Vitta.</param>
/// <param name="Ai">Excecao de IA da corretora (nula = padrao da Vitta).</param>
/// <param name="Usage">Uso do mes atual.</param>
public sealed record TenantDetailDto(
    TenantListItemDto Tenant, string? DefaultHost, IReadOnlyList<TenantUserDto> Users, TenantBookNumbers Book, TenantSetupStatus Setup,
    TenantUsageDto Usage, AiChoiceDto? Ai, IReadOnlyList<TenantModuleInfo> AllModules, IReadOnlyList<AuditEntryDto> Audit,
    Settings.BrandDto? Brand = null, TenantPlanDto? Plan = null);

public sealed record TenantModuleInfo(TenantModule Module, string Label);

public sealed record GetTenantDetailQuery(Guid Id) : IQuery<Result<TenantDetailDto>>;

public sealed class GetTenantDetailHandler(
    ISender sender, ITenantRepository tenants, ITenantContext tenant, IUserRepository users, IPlatformQueries queries, IAiSettingsRepository ai,
    IAuditRepository audit, TenantResolver resolver, TimeProvider time) : IQueryHandler<GetTenantDetailQuery, Result<TenantDetailDto>>
{
    public async ValueTask<Result<TenantDetailDto>> Handle(GetTenantDetailQuery q, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(q.Id, ct) is not { } t)
        {
            return TenantErrors.NotFound(q.Id);
        }

        var item = (await sender.Send(new GetTenantsQuery(), ct)).First(x => x.Id == t.Id);
        var month = DateOnly.FromDateTime(Common.AppClock.ToBrazil(time.GetUtcNow()));
        month = new DateOnly(month.Year, month.Month, 1);
        var usage = GetUsageReportHandler.Summarize(t.Id, t.Name, (await queries.UsageAsync(month, t.Id, ct)).Where(r => r.Month == month));
        var book = await queries.BookNumbersAsync(t.Id, ct);
        var setup = await queries.SetupAsync(t.Id, ct);
        var log = (await audit.ListAsync(t.Id, 30, ct))
            .Select(a => new AuditEntryDto(a.Id, a.CreatedAt, a.ActorEmail, a.Action, a.TenantId, t.Name, a.Details)).ToList();

        tenant.Use(t.Id);
        var primary = t.PrimaryAdminUserId;
        var list = (await users.ListAsync(ct)).OrderBy(u => u.Name)
            .Select(u => new TenantUserDto(u.Id, u.Name, u.Email, u.Phone, u.Role, u.IsActive, u.MustChangePassword, u.LastLoginAt, u.Id == primary))
            .ToList();
        var own = await ai.GetAsync(ct);
        var choice = own is null ? null : new AiChoiceDto(Settings.AiSettingsMapping.ToId(own.Provider), own.Model, own.Effort);
        var brand = await sender.Send(new Settings.GetBrandQuery(), ct);
        tenant.Use(null);
        var plan = await sender.Send(new GetTenantPlanQuery(t.Id), ct);

        return new TenantDetailDto(item, resolver.DefaultHostFor(t.Slug), list, book, setup, usage, choice,
            TenantModules.All.Select(m => new TenantModuleInfo(m, TenantModules.Label(m))).ToList(), log, brand, plan.IsSuccess ? plan.Value : null);
    }
}

// ---------- Usuarios da corretora (suporte) ----------

public sealed record ResetTenantUserPasswordCommand(Guid TenantId, Guid UserId, string TemporaryPassword) : ICommand<Result>;

public sealed class ResetTenantUserPasswordHandler(ITenantContext tenant, IUserRepository users, IPasswordHasher hasher, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<ResetTenantUserPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ResetTenantUserPasswordCommand c, CancellationToken ct)
    {
        tenant.Use(c.TenantId);
        if (await users.GetByIdAsync(c.UserId, ct) is not { } user)
        {
            return UserErrors.NotFound(c.UserId);
        }

        if (User.ValidatePassword(c.TemporaryPassword) is { IsFailure: true } weak)
        {
            return weak;
        }

        user.SetPasswordHash(hasher.Hash(user, c.TemporaryPassword), temporary: true);
        audit.Write("user.reset-password", c.TenantId, user.Email);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record SetTenantUserActiveCommand(Guid TenantId, Guid UserId, bool Active) : ICommand<Result>;

public sealed class SetTenantUserActiveHandler(ITenantContext tenant, IUserRepository users, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<SetTenantUserActiveCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantUserActiveCommand c, CancellationToken ct)
    {
        tenant.Use(c.TenantId);
        if (await users.GetByIdAsync(c.UserId, ct) is not { } user)
        {
            return UserErrors.NotFound(c.UserId);
        }

        if (!c.Active && user.Role == UserRole.Admin && user.IsActive && await users.CountActiveAdminsAsync(ct) <= 1)
        {
            return UserErrors.LastAdmin;
        }

        if (c.Active)
        {
            user.Activate();
        }
        else
        {
            user.Deactivate();
        }

        audit.Write(c.Active ? "user.activate" : "user.deactivate", c.TenantId, user.Email);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Entrar como a corretora (suporte) ----------

public sealed record EnterSupportCommand(Guid TenantId, string Reason) : ICommand<Result<LoginResponse>>;

public sealed class EnterSupportHandler(
    ICurrentUser current, IUserRepository users, ITenantRepository tenants, ITokenService tokens, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<EnterSupportCommand, Result<LoginResponse>>
{
    /// <summary>O acesso de suporte vale pouco tempo; depois a pessoa entra de novo (com novo motivo).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    public async ValueTask<Result<LoginResponse>> Handle(EnterSupportCommand c, CancellationToken ct)
    {
        var reason = (c.Reason ?? string.Empty).Trim();
        if (reason.Length is < 5 or > 300)
        {
            return Error.Validation("Support.ReasonRequired", "Diga o motivo do acesso (de 5 a 300 caracteres). Fica registrado.");
        }

        var me = current.UserId is { } id ? await users.FindForAuthAsync(id, ct) : null;
        if (me is not { IsSuperAdmin: true })
        {
            return AuthErrors.NotAuthenticated;
        }

        if (await tenants.GetByIdAsync(c.TenantId, ct) is not { } t)
        {
            return TenantErrors.NotFound(c.TenantId);
        }

        audit.Write("support.enter", t.Id, reason);
        await uow.SaveChangesAsync(ct);
        var token = tokens.CreateSupport(me, t.Id, Lifetime);
        return new LoginResponse(token.Token, token.ExpiresAt, UserDto.ForSupport(me, t));
    }
}

/// <summary>Saida do modo suporte (so registra; o front volta para o token do superadmin).</summary>
public sealed record ExitSupportCommand : ICommand<Result>;

public sealed class ExitSupportHandler(ICurrentUser current, AuditLog audit, IUnitOfWork uow) : ICommandHandler<ExitSupportCommand, Result>
{
    public async ValueTask<Result> Handle(ExitSupportCommand c, CancellationToken ct)
    {
        if (current.SupportTenantId is { } tenantId)
        {
            audit.Write("support.exit", tenantId);
            await uow.SaveChangesAsync(ct);
        }

        return Result.Success();
    }
}
