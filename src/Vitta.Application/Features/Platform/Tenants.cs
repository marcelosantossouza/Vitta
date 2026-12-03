using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Domain.Common;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Platform;

// Telas da equipe da Vitta (superadmin): cadastrar corretoras e o primeiro administrador de cada uma.
// O superadmin nao tem corretora, entao nao ve clientes, prospects etc. de ninguem.

public sealed record TenantListItemDto(Guid Id, string Name, string Slug, bool IsActive, DateTimeOffset CreatedAt, int UserCount);

public sealed record GetTenantsQuery : IQuery<IReadOnlyList<TenantListItemDto>>;

public sealed class GetTenantsHandler(ITenantRepository tenants) : IQueryHandler<GetTenantsQuery, IReadOnlyList<TenantListItemDto>>
{
    public async ValueTask<IReadOnlyList<TenantListItemDto>> Handle(GetTenantsQuery q, CancellationToken ct) =>
        (await tenants.ListAsync(ct)).Select(t => new TenantListItemDto(t.Id, t.Name, t.Slug, t.IsActive, t.CreatedAt, t.UserCount)).ToList();
}

// ---------- Criar corretora + primeiro administrador ----------

/// <param name="AdminPassword">Senha provisoria: o administrador troca no primeiro acesso.</param>
public sealed record CreateTenantCommand(string Name, string Slug, string AdminName, string AdminEmail, string AdminPassword) : ICommand<Result<Guid>>;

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

public sealed class CreateTenantHandler(ITenantRepository tenants, IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow)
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
        if (await tenants.GetBySlugAsync(tenant.Slug, ct) is not null)
        {
            return TenantErrors.SlugAlreadyExists;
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

        admin.Value.SetPasswordHash(hasher.Hash(admin.Value, c.AdminPassword), temporary: true);
        tenants.Add(tenant);
        users.Add(admin.Value);
        await uow.SaveChangesAsync(ct);
        return tenant.Id;
    }
}

// ---------- Renomear ----------

public sealed record RenameTenantCommand(Guid Id, string Name) : ICommand<Result>;

public sealed class RenameTenantHandler(ITenantRepository tenants, IUnitOfWork uow) : ICommandHandler<RenameTenantCommand, Result>
{
    public async ValueTask<Result> Handle(RenameTenantCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.Id, ct) is not { } tenant)
        {
            return TenantErrors.NotFound(c.Id);
        }

        var result = tenant.Rename(c.Name);
        if (result.IsFailure)
        {
            return result;
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Ativar / desativar (desativada: ninguem dela entra e as paginas publicas somem) ----------

public sealed record SetTenantActiveCommand(Guid Id, bool Active) : ICommand<Result>;

public sealed class SetTenantActiveHandler(ITenantRepository tenants, IUnitOfWork uow) : ICommandHandler<SetTenantActiveCommand, Result>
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

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
