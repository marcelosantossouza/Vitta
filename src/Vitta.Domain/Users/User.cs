using Vitta.Domain.Common;

namespace Vitta.Domain.Users;

/// <summary>Perfil de acesso. A API confere o perfil em cada rota; o front so esconde o que nao se aplica.</summary>
public enum UserRole
{
    /// <summary>Tudo, inclusive usuarios e Configuracoes (IA, e-mail diario).</summary>
    Admin = 1,

    /// <summary>Dia a dia completo: clientes, apolices, importacoes, prospeccao (inclusive excluir).</summary>
    Broker = 2,

    /// <summary>Ve e cadastra; nao exclui nem mexe em configuracoes.</summary>
    Assistant = 3,

    /// <summary>Equipe da Vitta: cadastra corretoras e seguradoras. Nao pertence a nenhuma corretora e nao ve os dados delas.</summary>
    SuperAdmin = 4,
}

/// <summary>Usuario do sistema (o corretor, assistentes...).</summary>
public sealed class User : AggregateRoot
{
    public const int MinPasswordLength = 8;
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private User() { } // EF

    private User(string name, string email, UserRole role, Guid? tenantId)
    {
        Name = name;
        Email = email;
        Role = role;
        TenantId = tenantId;
        IsActive = true;
    }

    /// <summary>
    /// Corretora do usuario. Nulo so para o superadmin. Quando nao informado na criacao, o banco preenche com a
    /// corretora da requisicao ao salvar.
    /// </summary>
    public Guid? TenantId { get; private set; }

    public bool IsSuperAdmin => Role == UserRole.SuperAdmin;

    public string Name { get; private set; } = null!;

    /// <summary>Sempre em minusculas.</summary>
    public string Email { get; private set; } = null!;

    /// <summary>Celular com DDD, so digitos (WhatsApp); opcional.</summary>
    public string? Phone { get; private set; }

    public string PasswordHash { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Senha provisoria (definida por um administrador): pede troca no proximo acesso.</summary>
    public bool MustChangePassword { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }
    public int FailedLoginCount { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>Usuario de uma corretora (nunca superadmin).</summary>
    /// <param name="tenantId">Corretora; nulo = a da requisicao (preenchida ao salvar).</param>
    public static Result<User> Create(string name, string email, UserRole role = UserRole.Admin, Guid? tenantId = null)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email))
        {
            return Error.Validation("User.Invalid", "Nome e e-mail são obrigatórios.");
        }

        if (!IsTenantRole(role))
        {
            return UserErrors.InvalidRole;
        }

        return new User(name.Trim(), NormalizeEmail(email), role, tenantId);
    }

    /// <summary>Usuario da equipe da Vitta (sem corretora).</summary>
    public static Result<User> CreateSuperAdmin(string name, string email)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email))
        {
            return Error.Validation("User.Invalid", "Nome e e-mail são obrigatórios.");
        }

        return new User(name.Trim(), NormalizeEmail(email), UserRole.SuperAdmin, null);
    }

    /// <summary>Perfis que uma corretora pode dar aos seus usuarios.</summary>
    public static bool IsTenantRole(UserRole role) => role is UserRole.Admin or UserRole.Broker or UserRole.Assistant;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static Result ValidatePassword(string? password) =>
        password is null || password.Length < MinPasswordLength ? UserErrors.WeakPassword : Result.Success();

    /// <summary>Senha redefinida por outra pessoa: aparelhos com rosto/digital ativados antes disso deixam de valer.</summary>
    public DateTimeOffset? PasskeysValidFrom { get; private set; }

    public bool Trusts(UserPasskey passkey) => passkey.UserId == Id && (PasskeysValidFrom is not { } from || passkey.CreatedAt >= from);

    /// <param name="temporary">true quando um administrador define a senha por outra pessoa.</param>
    public void SetPasswordHash(string hash, bool temporary = false)
    {
        PasswordHash = hash;
        MustChangePassword = temporary;
        if (temporary)
        {
            PasskeysValidFrom = DateTimeOffset.UtcNow;
        }

        FailedLoginCount = 0;
        LockedUntil = null;
        Touch();
    }

    /// <summary>
    /// Codigo secreto do endereco da agenda (.ics, #26). Quem tem o endereco ve a agenda sem login: por isso e aleatorio,
    /// da pessoa, e pode ser trocado ou desligado. Nulo = sem agenda.
    /// </summary>
    public string? CalendarToken { get; private set; }

    /// <summary>Endereco novo (o anterior para na hora) ou nulo para desligar.</summary>
    public void SetCalendarToken(string? token)
    {
        CalendarToken = token;
        Touch();
    }

    public Result Update(string name, UserRole role)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("User.Invalid", "Nome é obrigatório.");
        }

        if (IsSuperAdmin ? role != UserRole.SuperAdmin : !IsTenantRole(role))
        {
            return UserErrors.InvalidRole;
        }

        Name = name.Trim();
        Role = role;
        Touch();
        return Result.Success();
    }

    /// <summary>Celular para o WhatsApp: guarda so os digitos (10 a 13, com ou sem 55). Vazio apaga.</summary>
    public Result SetPhone(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length > 0 && digits.Length is < 10 or > 13)
        {
            return Error.Validation("User.InvalidPhone", "Celular inválido. Use DDD + número (ex.: 11 98765-4321).");
        }

        Phone = digits.Length == 0 ? null : digits;
        Touch();
        return Result.Success();
    }

    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        Touch();
    }

    public bool IsLockedOut(DateTimeOffset now) => LockedUntil is { } until && until > now;

    public void RegisterLogin(DateTimeOffset now)
    {
        LastLoginAt = now;
        FailedLoginCount = 0;
        LockedUntil = null;
    }

    /// <summary>Senha errada: depois de <see cref="MaxFailedLogins"/> seguidas, bloqueia por <see cref="LockoutDuration"/>.</summary>
    public void RegisterFailedLogin(DateTimeOffset now)
    {
        FailedLoginCount++;
        if (FailedLoginCount >= MaxFailedLogins)
        {
            LockedUntil = now + LockoutDuration;
            FailedLoginCount = 0;
        }
    }
}

public static class UserErrors
{
    public static readonly Error InvalidRole = Error.Validation("User.InvalidRole", "Perfil inválido.");
    public static readonly Error WeakPassword = Error.Validation("User.WeakPassword", $"A senha precisa ter ao menos {User.MinPasswordLength} caracteres.");
    public static readonly Error EmailAlreadyExists = Error.Conflict("User.EmailAlreadyExists", "Já existe um usuário com este e-mail.");
    public static readonly Error CannotChangeOwnAccess = Error.Validation("User.CannotChangeOwnAccess",
        "Você não pode mudar o próprio perfil nem se desativar. Peça a outro administrador.");
    public static readonly Error LastAdmin = Error.Validation("User.LastAdmin", "É preciso manter ao menos um administrador ativo.");
    public static readonly Error WrongCurrentPassword = Error.Validation("User.WrongCurrentPassword", "A senha atual não confere.");
    public static Error NotFound(Guid id) => Error.NotFound("User.NotFound", "Usuário não encontrado.");
}
