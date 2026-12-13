using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Auth;

public sealed class SeedAdminOptions
{
    public const string SectionName = "Auth:SeedAdmin";

    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? Password { get; init; }
}

/// <summary>Superadmin (equipe da Vitta). Secao Auth:SuperAdmin; opcional.</summary>
public sealed class SuperAdminOptions
{
    public const string SectionName = "Auth:SuperAdmin";

    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? Password { get; init; }
}

/// <summary>Usuarios iniciais, vindos da configuracao.</summary>
public sealed class AdminUserSeeder(IUserRepository users, ITenantRepository tenants, IPasswordHasher hasher, IUnitOfWork uow, ILogger<AdminUserSeeder> logger)
{
    /// <summary>
    /// Banco sem nenhum usuario: cria o administrador da corretora padrao. Se ainda nao houver corretora nenhuma,
    /// cria a padrao com o nome e o endereco da configuracao (Tenancy:DefaultName / DefaultSlug).
    /// </summary>
    public async Task SeedAsync(SeedAdminOptions options, TenancyOptions? tenancy = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password) || await users.AnyAsync(ct))
        {
            return;
        }

        var tenantId = Tenant.DefaultId;
        if (await tenants.GetByIdAsync(tenantId, ct) is null)
        {
            var created = Tenant.Create(tenancy?.DefaultName ?? "Minha Corretora", tenancy?.DefaultSlug ?? "corretora", tenantId);
            if (created.IsFailure)
            {
                logger.LogWarning("Corretora padrao nao criada: {Error}", created.Error.Message);
                return;
            }

            tenants.Add(created.Value);
        }

        var user = User.Create(options.Name ?? "Administrador", options.Email, UserRole.Admin, tenantId).Value;
        user.SetPasswordHash(hasher.Hash(user, options.Password));
        users.Add(user);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation("Usuario inicial {Email} criado.", user.Email);
    }

    /// <summary>Cria o superadmin se ainda nao existir nenhum. E-mail ja usado por outra pessoa: so avisa.</summary>
    public async Task SeedSuperAdminAsync(SuperAdminOptions options, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password) || await users.AnySuperAdminAsync(ct))
        {
            return;
        }

        var user = User.CreateSuperAdmin(options.Name ?? "Equipe Vitta", options.Email).Value;
        if (await users.GetByEmailAsync(user.Email, ct) is not null)
        {
            logger.LogWarning("Superadmin nao criado: o e-mail {Email} ja pertence a um usuario de corretora.", user.Email);
            return;
        }

        if (User.ValidatePassword(options.Password).IsFailure)
        {
            logger.LogWarning("Superadmin nao criado: a senha precisa ter ao menos {Min} caracteres.", User.MinPasswordLength);
            return;
        }

        user.SetPasswordHash(hasher.Hash(user, options.Password));
        users.Add(user);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation("Superadmin {Email} criado.", user.Email);
    }
}
