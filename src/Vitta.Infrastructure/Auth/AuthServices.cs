using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vitta.Application.Abstractions.Auth;
using Vitta.Domain.Users;
using IAppPasswordHasher = Vitta.Application.Abstractions.Auth.IPasswordHasher;

namespace Vitta.Infrastructure.Auth;

/// <summary>Hash de senha com o algoritmo do ASP.NET Core Identity (PBKDF2, salt, iteracoes).</summary>
internal sealed class IdentityPasswordHasher : IAppPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(User user, string hash, string password) =>
        _hasher.VerifyHashedPassword(user, hash, password) is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
}

internal sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider time) : ITokenService
{
    public AccessToken Create(User user)
    {
        var o = options.Value;
        var expires = time.GetUtcNow().AddHours(o.ExpiresHours);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Name, user.Name),
                new Claim("role", user.Role.ToString()),
                .. user.TenantId is { } tenantId ? [new Claim("tid", tenantId.ToString())] : Array.Empty<Claim>(),
            ]),
            SigningCredentials = new SigningCredentials(o.SigningKey(), SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }

    /// <summary>Claim "sup" = corretora do modo suporte; a API transforma em administrador daquela corretora.</summary>
    public AccessToken CreateSupport(User superAdmin, Guid tenantId, TimeSpan lifetime)
    {
        var o = options.Value;
        var expires = time.GetUtcNow().Add(lifetime);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, superAdmin.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, superAdmin.Email),
                new Claim(JwtRegisteredClaimNames.Name, superAdmin.Name),
                new Claim("role", superAdmin.Role.ToString()),
                new Claim(SupportClaim, tenantId.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(o.SigningKey(), SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }

    public const string SupportClaim = "sup";
}
