using Microsoft.IdentityModel.JsonWebTokens;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Platform;

namespace Vitta.API.Infrastructure;

internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser, IActorContext
{
    public Guid? UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;

    public Guid? SupportTenantId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(AuthPolicies.SupportClaim)?.Value, out var id) ? id : null;

    public string Email => accessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Email)?.Value ?? "sistema";

    public bool IsSupport => SupportTenantId is not null;
}
