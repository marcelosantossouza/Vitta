using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Domain.Users;

namespace Vitta.API.Infrastructure;

/// <summary>Politicas de acesso por perfil. Sem politica, a rota so exige estar logado.</summary>
internal static class AuthPolicies
{
    public const string RoleClaim = "role";
    public const string TenantClaim = "tid";

    /// <summary>Modo suporte: corretora em que o superadmin entrou ("entrar como").</summary>
    public const string SupportClaim = "sup";

    /// <summary>Rotas do dia a dia: usuario de uma corretora (o superadmin nao tem corretora).</summary>
    public const string TenantMember = "TenantMember";

    /// <summary>Equipe da Vitta: corretoras e seguradoras.</summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>Usuarios e Configuracoes.</summary>
    public const string Admin = "Admin";

    /// <summary>Excluir registros (assistentes nao excluem).</summary>
    public const string CanDelete = "CanDelete";

    /// <summary>Aprovar posts das redes sociais (assistentes preparam, corretor/admin aprovam).</summary>
    public const string CanApprove = "CanApprove";

    public static IServiceCollection AddVittaAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(TenantMember, p => p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Broker), nameof(UserRole.Assistant)))
            .AddPolicy(SuperAdmin, p => p.RequireRole(nameof(UserRole.SuperAdmin)))
            .AddPolicy(Admin, p => p.RequireRole(nameof(UserRole.Admin)))
            .AddPolicy(CanDelete, p => p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Broker)))
            .AddPolicy(CanApprove, p => p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Broker)));
        return services;
    }

    /// <summary>
    /// Depois de validar a assinatura do token, confere o usuario no banco: desativado (ou de corretora desativada)
    /// perde o acesso na hora, e perfil e corretora valem os atuais (nao os de quando o token foi emitido).
    /// Daqui em diante o banco so enxerga os dados da corretora do usuario.
    /// </summary>
    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        if (!Guid.TryParse(context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId))
        {
            context.Fail("Token sem usuario.");
            return;
        }

        var services = context.HttpContext.RequestServices;
        var ct = context.HttpContext.RequestAborted;
        var user = await services.GetRequiredService<IUserRepository>().FindForAuthAsync(userId, ct);
        if (user is null || !user.IsActive)
        {
            context.Fail("Usuario inexistente ou desativado.");
            return;
        }

        if (!user.IsSuperAdmin
            && (user.TenantId is not { } tenantId || await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct) is not { IsActive: true }))
        {
            context.Fail("Corretora desativada.");
            return;
        }

        // Modo suporte: superadmin age como administrador da corretora escolhida (token curto, auditado na entrada).
        var role = user.Role;
        var tenantOfRequest = user.TenantId;
        if (user.IsSuperAdmin && Guid.TryParse(context.Principal?.FindFirst(SupportClaim)?.Value, out var supportTenant))
        {
            if (await services.GetRequiredService<ITenantRepository>().GetByIdAsync(supportTenant, ct) is null)
            {
                context.Fail("Corretora do suporte nao existe.");
                return;
            }

            role = UserRole.Admin;
            tenantOfRequest = supportTenant;
        }

        services.GetRequiredService<ITenantContext>().Use(tenantOfRequest);

        if (context.Principal!.Identity is ClaimsIdentity identity)
        {
            foreach (var claim in identity.FindAll(RoleClaim).Concat(identity.FindAll(TenantClaim)).ToList())
            {
                identity.RemoveClaim(claim);
            }

            identity.AddClaim(new Claim(RoleClaim, role.ToString()));
            if (tenantOfRequest is { } tid)
            {
                identity.AddClaim(new Claim(TenantClaim, tid.ToString()));
            }
        }
    }
}
