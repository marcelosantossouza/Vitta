using System.Text.Json;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Domain.Common;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Auth;

// Entrar com rosto ou digital (passkey/WebAuthn, #39). A senha continua valendo sempre.

/// <summary>Desafio de uso unico (alguns minutos). Options vai para navigator.credentials.</summary>
public sealed record PasskeyChallenge(string Ticket, JsonElement Options);

public sealed record NewPasskey(string CredentialId, byte[] PublicKey, long SignCount);

/// <summary>Regras do WebAuthn (Infrastructure). Origin = endereco em que a pagina esta aberta.</summary>
public interface IPasskeyService
{
    /// <summary>Falso quando o endereco nao e o do Vitta (ex.: dominio proprio da corretora) ou nao foi configurado.</summary>
    bool Supports(string? origin);
    PasskeyChallenge StartRegistration(User user, IEnumerable<string> existingCredentialIds, string origin);
    /// <summary>Nulo = desafio vencido, de outra pessoa ou resposta invalida.</summary>
    Task<NewPasskey?> FinishRegistrationAsync(string ticket, JsonElement credential, Guid userId, string origin, CancellationToken ct = default);
    PasskeyChallenge StartLogin(string origin);
    /// <summary>Id da credencial usada na resposta (ainda nao verificada).</summary>
    string? CredentialIdOf(JsonElement credential);
    /// <summary>Novo contador; nulo = desafio vencido ou assinatura invalida.</summary>
    Task<long?> FinishLoginAsync(string ticket, JsonElement credential, UserPasskey passkey, string origin, CancellationToken ct = default);
}

public interface IPasskeyRepository
{
    Task<UserPasskey?> GetByCredentialAsync(string credentialId, CancellationToken ct = default);
    Task<IReadOnlyList<UserPasskey>> ListAsync(Guid userId, CancellationToken ct = default);
    void Add(UserPasskey passkey);
    void Remove(UserPasskey passkey);
}

public static class PasskeyErrors
{
    public static readonly Error WrongAddress = Error.Validation("Passkey.Address",
        "Entrar com rosto ou digital só funciona no endereço principal do Vitta. Aqui, use a senha.");
    public static readonly Error Failed = Error.Validation("Passkey.Failed", "Não foi possível confirmar seu rosto ou digital. Tente de novo ou use a senha.");
    public static readonly Error Unknown = Error.NotFound("Passkey.Unknown", "Este aparelho não está mais autorizado. Entre com a senha e ative de novo.");
    public static readonly Error Support = Error.Conflict("Passkey.Support", "Não disponível no modo suporte.");
    public static readonly Error TooMany = Error.Conflict("Passkey.TooMany", $"Limite de {UserPasskey.MaxPerUser} aparelhos. Remova um para ativar outro.");
}

public sealed record PasskeyDto(Guid Id, string DeviceName, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

// ---- Meus aparelhos ----
public sealed record GetPasskeysQuery : IQuery<Result<IReadOnlyList<PasskeyDto>>>;

public sealed class GetPasskeysHandler(ICurrentUser current, IUserRepository users, IPasskeyRepository passkeys)
    : IQueryHandler<GetPasskeysQuery, Result<IReadOnlyList<PasskeyDto>>>
{
    public async ValueTask<Result<IReadOnlyList<PasskeyDto>>> Handle(GetPasskeysQuery q, CancellationToken ct)
    {
        if (current.UserId is not { } id || await users.FindForAuthAsync(id, ct) is not { } user)
        {
            return AuthErrors.NotAuthenticated;
        }

        return (await passkeys.ListAsync(id, ct)).Where(user.Trusts).OrderByDescending(p => p.LastUsedAt ?? p.CreatedAt)
            .Select(p => new PasskeyDto(p.Id, p.DeviceName, p.CreatedAt, p.LastUsedAt)).ToList();
    }
}

public sealed record RemovePasskeyCommand(Guid Id) : ICommand<Result>;

public sealed class RemovePasskeyHandler(ICurrentUser current, IPasskeyRepository passkeys, IUnitOfWork uow) : ICommandHandler<RemovePasskeyCommand, Result>
{
    public async ValueTask<Result> Handle(RemovePasskeyCommand c, CancellationToken ct)
    {
        if (current.UserId is not { } userId)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (current.SupportTenantId is not null)
        {
            return PasskeyErrors.Support;
        }

        if ((await passkeys.ListAsync(userId, ct)).FirstOrDefault(p => p.Id == c.Id) is { } passkey)
        {
            passkeys.Remove(passkey);
            await uow.SaveChangesAsync(ct);
        }

        return Result.Success();
    }
}

// ---- Ativar neste aparelho (ja logado) ----
public sealed record StartPasskeyCommand(string? Origin) : ICommand<Result<PasskeyChallenge>>;

public sealed class StartPasskeyHandler(ICurrentUser current, IUserRepository users, IPasskeyRepository passkeys, IPasskeyService service, IUnitOfWork uow)
    : ICommandHandler<StartPasskeyCommand, Result<PasskeyChallenge>>
{
    public async ValueTask<Result<PasskeyChallenge>> Handle(StartPasskeyCommand c, CancellationToken ct)
    {
        if (current.UserId is not { } id || await users.FindForAuthAsync(id, ct) is not { MustChangePassword: false } user)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (current.SupportTenantId is not null)
        {
            return PasskeyErrors.Support;
        }

        if (!service.Supports(c.Origin))
        {
            return PasskeyErrors.WrongAddress;
        }

        var mine = await passkeys.ListAsync(id, ct);
        foreach (var old in mine.Where(p => !user.Trusts(p)))
        {
            passkeys.Remove(old); // de antes da redefinicao da senha: nao vale mais e bloquearia ativar de novo
        }

        await uow.SaveChangesAsync(ct);
        var valid = mine.Where(user.Trusts).ToList();
        return valid.Count >= UserPasskey.MaxPerUser ? PasskeyErrors.TooMany : service.StartRegistration(user, valid.Select(p => p.CredentialId), c.Origin!);
    }
}

public sealed record AddPasskeyCommand(string Ticket, JsonElement Credential, string? DeviceName, string? Origin) : ICommand<Result<Guid>>;

public sealed class AddPasskeyHandler(ICurrentUser current, IPasskeyRepository passkeys, IPasskeyService service, IUnitOfWork uow)
    : ICommandHandler<AddPasskeyCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(AddPasskeyCommand c, CancellationToken ct)
    {
        if (current.UserId is not { } id)
        {
            return AuthErrors.NotAuthenticated;
        }

        if (current.SupportTenantId is not null)
        {
            return PasskeyErrors.Support;
        }

        if (!service.Supports(c.Origin))
        {
            return PasskeyErrors.WrongAddress;
        }

        if (await service.FinishRegistrationAsync(c.Ticket ?? string.Empty, c.Credential, id, c.Origin!, ct) is not { } created
            || await passkeys.GetByCredentialAsync(created.CredentialId, ct) is not null)
        {
            return PasskeyErrors.Failed;
        }

        var passkey = UserPasskey.Create(id, created.CredentialId, created.PublicKey, created.SignCount, c.DeviceName);
        passkeys.Add(passkey);
        await uow.SaveChangesAsync(ct);
        return passkey.Id;
    }
}

// ---- Entrar ----
public sealed record StartPasskeyLoginCommand(string? Origin) : ICommand<Result<PasskeyChallenge>>;

public sealed class StartPasskeyLoginHandler(IPasskeyService service) : ICommandHandler<StartPasskeyLoginCommand, Result<PasskeyChallenge>>
{
    public ValueTask<Result<PasskeyChallenge>> Handle(StartPasskeyLoginCommand c, CancellationToken ct) =>
        ValueTask.FromResult<Result<PasskeyChallenge>>(service.Supports(c.Origin) ? service.StartLogin(c.Origin!) : PasskeyErrors.WrongAddress);
}

public sealed record PasskeyLoginCommand(string Ticket, JsonElement Credential, string? Origin) : ICommand<Result<LoginResponse>>;

public sealed class PasskeyLoginHandler(
    IPasskeyRepository passkeys, IPasskeyService service, IUserRepository users, ITenantRepository tenants, ITokenService tokens,
    IUnitOfWork uow, TimeProvider time) : ICommandHandler<PasskeyLoginCommand, Result<LoginResponse>>
{
    public async ValueTask<Result<LoginResponse>> Handle(PasskeyLoginCommand c, CancellationToken ct)
    {
        if (!service.Supports(c.Origin))
        {
            return PasskeyErrors.WrongAddress;
        }

        if (service.CredentialIdOf(c.Credential) is not { } credentialId)
        {
            return PasskeyErrors.Failed;
        }

        if (await passkeys.GetByCredentialAsync(credentialId, ct) is not { } passkey)
        {
            return PasskeyErrors.Unknown;
        }

        if (await service.FinishLoginAsync(c.Ticket ?? string.Empty, c.Credential, passkey, c.Origin!, ct) is not { } signCount)
        {
            return PasskeyErrors.Failed;
        }

        // Senha redefinida por outra pessoa (aparelho perdido, conta em risco): o aparelho antigo deixa de valer.
        if (await users.FindForAuthAsync(passkey.UserId, ct) is not { IsActive: true } user || !user.Trusts(passkey))
        {
            return PasskeyErrors.Unknown;
        }

        var tenant = user.TenantId is { } tenantId ? await tenants.GetByIdAsync(tenantId, ct) : null;
        if (!user.IsSuperAdmin && tenant is not { IsActive: true })
        {
            return AuthErrors.TenantInactive;
        }

        var now = time.GetUtcNow();
        passkey.RegisterUse(signCount, now);
        user.RegisterLogin(now);
        await uow.SaveChangesAsync(ct);
        var token = tokens.Create(user);
        return new LoginResponse(token.Token, token.ExpiresAt, UserDto.From(user, tenant));
    }
}
