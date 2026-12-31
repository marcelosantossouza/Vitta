using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Domain.Common;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Auth;

/// <param name="MustChangePassword">Senha provisoria: o front leva para a troca antes de liberar o sistema.</param>
/// <param name="TenantName">Corretora do usuario (nulo para o superadmin).</param>
/// <param name="Modules">Recursos pagos liberados para a corretora (em teste gratis, todos).</param>
/// <param name="AiTurnedOff">A corretora desligou a IA (#24): os modulos de IA do plano ficam parados.</param>
/// <param name="Support">Superadmin dentro da corretora ("entrar como"): o front mostra o aviso e o botao de sair.</param>
public sealed record UserDto(
    Guid Id, string Name, string Email, UserRole Role, bool MustChangePassword, string? TenantName,
    IReadOnlyList<TenantModule>? Modules = null, bool Support = false, string? TenantSlug = null, TenantStatus? TenantStatus = null, bool AiTurnedOff = false)
{
    public static UserDto From(User u, Tenant? tenant) => new(u.Id, u.Name, u.Email, u.Role, u.MustChangePassword, tenant?.Name,
        tenant is null ? [] : Platform.ModuleGate.Enabled(tenant, DateTimeOffset.UtcNow), false, tenant?.Slug, tenant?.Status, tenant?.AiTurnedOff ?? false);

    /// <summary>Superadmin agindo como administrador da corretora.</summary>
    public static UserDto ForSupport(User superAdmin, Tenant tenant) => new(superAdmin.Id, superAdmin.Name, superAdmin.Email, UserRole.Admin, false,
        tenant.Name, Platform.ModuleGate.Enabled(tenant, DateTimeOffset.UtcNow), true, tenant.Slug, tenant.Status, tenant.AiTurnedOff);
}

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);

public static class AuthErrors
{
    public static readonly Error InvalidCredentials = new("Auth.InvalidCredentials", "E-mail ou senha inválidos.", ErrorType.Unauthorized);
    public static readonly Error NotAuthenticated = new("Auth.NotAuthenticated", "Usuário não autenticado.", ErrorType.Unauthorized);
    public static readonly Error TenantInactive = new("Auth.TenantInactive", "O acesso desta corretora está suspenso. Fale com a equipe da Vitta.", ErrorType.Unauthorized);
    public static Error LockedOut(DateTimeOffset until) => new("Auth.LockedOut",
        $"Muitas tentativas com senha errada. Tente de novo em alguns minutos (liberado às {until.ToOffset(TimeSpan.FromHours(-3)):HH:mm}, horário de Brasília).",
        ErrorType.Unauthorized);
}

// ---- Login ----
public sealed record LoginCommand(string Email, string Password) : ICommand<Result<LoginResponse>>;

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public sealed class LoginHandler(IUserRepository users, ITenantRepository tenants, IPasswordHasher hasher, ITokenService tokens, IUnitOfWork uow, TimeProvider time)
    : ICommandHandler<LoginCommand, Result<LoginResponse>>
{
    public async ValueTask<Result<LoginResponse>> Handle(LoginCommand command, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var user = await users.GetByEmailAsync(User.NormalizeEmail(command.Email), ct);
        // Usuario inexistente ou desativado: mesma mensagem de senha errada (nao revela quais e-mails existem).
        if (user is null || !user.IsActive)
        {
            return AuthErrors.InvalidCredentials;
        }

        if (user.IsLockedOut(now))
        {
            return AuthErrors.LockedOut(user.LockedUntil!.Value);
        }

        if (!hasher.Verify(user, user.PasswordHash, command.Password))
        {
            user.RegisterFailedLogin(now);
            await uow.SaveChangesAsync(ct);
            return user.IsLockedOut(now) ? AuthErrors.LockedOut(user.LockedUntil!.Value) : AuthErrors.InvalidCredentials;
        }

        // So depois da senha certa, para nao revelar quais e-mails existem.
        var tenant = user.TenantId is { } tenantId ? await tenants.GetByIdAsync(tenantId, ct) : null;
        if (!user.IsSuperAdmin && tenant is not { IsActive: true })
        {
            return AuthErrors.TenantInactive;
        }

        user.RegisterLogin(now);
        await uow.SaveChangesAsync(ct);
        var token = tokens.Create(user);
        return new LoginResponse(token.Token, token.ExpiresAt, UserDto.From(user, tenant));
    }
}

// ---- Me ----
public sealed record GetCurrentUserQuery : IQuery<Result<UserDto>>;

public sealed class GetCurrentUserHandler(ICurrentUser current, IUserRepository users, ITenantRepository tenants)
    : IQueryHandler<GetCurrentUserQuery, Result<UserDto>>
{
    public async ValueTask<Result<UserDto>> Handle(GetCurrentUserQuery query, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindForAuthAsync(id, ct) : null;
        if (user is null)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (user.IsSuperAdmin && current.SupportTenantId is { } supportId && await tenants.GetByIdAsync(supportId, ct) is { } supported)
        {
            return UserDto.ForSupport(user, supported);
        }

        var tenant = user.TenantId is { } tenantId ? await tenants.GetByIdAsync(tenantId, ct) : null;
        return UserDto.From(user, tenant);
    }
}

// ---- Trocar a propria senha ----
public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand<Result>;

public sealed class ChangePasswordHandler(ICurrentUser current, IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow)
    : ICommandHandler<ChangePasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ChangePasswordCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindForAuthAsync(id, ct) : null;
        if (user is null)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (!hasher.Verify(user, user.PasswordHash, c.CurrentPassword ?? string.Empty))
        {
            return UserErrors.WrongCurrentPassword;
        }

        var valid = User.ValidatePassword(c.NewPassword);
        if (valid.IsFailure)
        {
            return valid;
        }

        if (c.NewPassword == c.CurrentPassword)
        {
            return Error.Validation("User.SamePassword", "A nova senha precisa ser diferente da atual.");
        }

        user.SetPasswordHash(hasher.Hash(user, c.NewPassword));
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
