using System.Net;
using FluentValidation;
using Mediator;
using Microsoft.Extensions.Logging;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Common;
using Vitta.Application.Features.Auth;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Features.Platform;

// Pronto para vender (#20): cadastro pelo site com teste gratis, aceite dos termos (LGPD), precos publicos,
// exportar os dados e cancelar a conta (so leitura; nada e apagado).

public interface ILegalAcceptanceRepository
{
    void Add(LegalAcceptance acceptance);
    Task<bool> HasCurrentAsync(Guid tenantId, CancellationToken ct = default);
    Task<LegalAcceptance?> LatestAsync(Guid tenantId, CancellationToken ct = default);
}

/// <summary>Monta o arquivo com todos os dados da corretora (Persistence).</summary>
public interface IAccountExporter
{
    Task<byte[]> ExportAsync(Guid tenantId, string tenantName, CancellationToken ct = default);
}

public static class TenantSlugs
{
    /// <summary>Endereco livre a partir do nome (nome-2, nome-3...). Nulo se nao achar.</summary>
    public static async Task<string?> UniqueAsync(ITenantRepository tenants, string name, CancellationToken ct)
    {
        var baseSlug = ProposalMath.Slugify(name);
        var slug = baseSlug;
        for (var i = 2; await tenants.GetBySlugAsync(slug, ct) is not null || !Tenant.IsValidSlug(slug); i++)
        {
            if (i > 50)
            {
                return null;
            }

            slug = $"{baseSlug}-{i}";
        }

        return slug;
    }
}

// ---------- Precos publicos ----------

public sealed record PublicPlanDto(PlanDefinition Plan, IReadOnlyList<string> ModuleLabels, string PolicyLimit, decimal AnnualTotal);

public sealed record PublicPlansDto(IReadOnlyList<PublicPlanDto> Plans, int TrialDays, int AnnualMonthsCharged, PlanTier FounderTier, decimal FounderPrice, int FounderMonths);

public sealed record GetPublicPlansQuery : IQuery<PublicPlansDto>;

public sealed class GetPublicPlansHandler(PlanCatalogProvider plans) : IQueryHandler<GetPublicPlansQuery, PublicPlansDto>
{
    public async ValueTask<PublicPlansDto> Handle(GetPublicPlansQuery q, CancellationToken ct)
    {
        var c = await plans.GetAsync(ct);
        var list = c.Plans.Select((p, i) => new PublicPlanDto(
            p, p.Modules.Select(TenantModules.Label).ToList(), ProposalMath.PolicyLimit(c, p), p.MonthlyPrice * c.AnnualMonthsCharged)).ToList();
        return new PublicPlansDto(list, c.TrialDays, c.AnnualMonthsCharged, c.FounderTier, c.FounderPrice, c.FounderMonths);
    }
}

// ---------- Cadastro pelo site ----------

/// <param name="Website">Campo escondido (robo preenche; gente nao).</param>
public sealed record SignupCommand(
    string BrokerName, string AdminName, string Email, string? Phone, string Password, int ActivePolicies, int Users, bool AcceptTerms, string? Website,
    string? Ip = null, string? UserAgent = null) : ICommand<Result<LoginResponse>>;

internal sealed class SignupValidator : AbstractValidator<SignupCommand>
{
    public SignupValidator()
    {
        RuleFor(x => x.BrokerName).NotEmpty().MaximumLength(120).WithName("Nome da corretora");
        RuleFor(x => x.AdminName).NotEmpty().MaximumLength(150).WithName("Seu nome");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200).WithName("E-mail");
        RuleFor(x => x.ActivePolicies).InclusiveBetween(0, 1_000_000).WithName("Apólices ativas");
        RuleFor(x => x.Users).InclusiveBetween(1, 500).WithName("Usuários");
    }
}

public sealed class SignupHandler(
    ITenantRepository tenants, IUserRepository users, IPasswordHasher hasher, ILegalAcceptanceRepository legal, PlanCatalogProvider plans, ISender sender,
    IEmailSender email, AuditLog audit, TimeProvider time, IUnitOfWork uow, ILogger<SignupHandler> logger) : ICommandHandler<SignupCommand, Result<LoginResponse>>
{
    public async ValueTask<Result<LoginResponse>> Handle(SignupCommand c, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(c.Website))
        {
            return Error.Validation("Signup.Bot", "Não foi possível concluir o cadastro.");
        }

        if (!c.AcceptTerms)
        {
            return Error.Validation("Signup.Terms", "Para criar a conta, aceite os termos de uso, a política de privacidade e o acordo de tratamento de dados.");
        }

        if (await TenantSlugs.UniqueAsync(tenants, c.BrokerName, ct) is not { } slug)
        {
            return Error.Conflict("Signup.Slug", "Não foi possível criar o endereço da corretora. Tente outro nome.");
        }

        var tier = (await plans.GetAsync(ct)).Classify(c.ActivePolicies, c.Users);
        var created = await sender.Send(new CreateTenantCommand(c.BrokerName.Trim(), slug, c.AdminName.Trim(), c.Email, c.Password, TenantStatus.Trial, null, tier), ct);
        if (created.IsFailure)
        {
            return created.Error.Code == UserErrors.EmailAlreadyExists.Code
                ? Error.Conflict(created.Error.Code, "Já existe uma conta com este e-mail. Entre pelo login ou peça uma nova senha.")
                : created.Error;
        }

        // A senha foi escolhida pela propria pessoa: nao precisa trocar no primeiro acesso.
        var admin = (await users.GetByEmailAsync(c.Email.Trim().ToLowerInvariant(), ct))!;
        admin.SetPasswordHash(hasher.Hash(admin, c.Password), temporary: false);
        if (!string.IsNullOrWhiteSpace(c.Phone))
        {
            admin.SetPhone(c.Phone);
        }

        legal.Add(LegalAcceptance.Create(created.Value, admin.Id, admin.Email, "cadastro", time.GetUtcNow(), c.Ip, c.UserAgent));
        audit.Write("tenant.signup", created.Value, $"{c.BrokerName.Trim()} ({admin.Email}) pelo site; porte {tier}; {c.ActivePolicies} apólices, {c.Users} usuário(s)");
        await uow.SaveChangesAsync(ct);

        await WelcomeAsync(c, ct);
        return await sender.Send(new LoginCommand(c.Email, c.Password), ct);
    }

    private async Task WelcomeAsync(SignupCommand c, CancellationToken ct)
    {
        if (!email.IsConfigured)
        {
            return;
        }

        var url = (email.AppUrl ?? string.Empty).TrimEnd('/');
        var days = (await plans.GetAsync(ct)).TrialDays;
        var name = WebUtility.HtmlEncode(c.AdminName.Trim().Split(' ')[0]);
        try
        {
            await email.SendAsync(new EmailMessage([c.Email.Trim()], "Bem-vinda à Vitta!",
                $"<div style=\"font-family:Arial,sans-serif\"><p>Olá, {name}!</p><p>A {WebUtility.HtmlEncode(c.BrokerName.Trim())} já está na Vitta, com {days} dias de teste grátis e tudo liberado.</p>"
                + $"<p>Comece importando a planilha de uma seguradora: <a href=\"{url}/entrar\">{url}/entrar</a></p><p>Qualquer dúvida, é só responder este e-mail.</p><p>Equipe Vitta</p></div>",
                $"Olá, {c.AdminName.Trim()}! A {c.BrokerName.Trim()} já está na Vitta, com {days} dias de teste grátis. Entre em {url}/entrar."), ct);
        }
        catch (EmailSendException ex)
        {
            logger.LogWarning(ex, "Boas-vindas nao enviadas para {Email}", c.Email);
        }
    }
}

// ---------- Aceite dos termos ----------

/// <param name="CanceledAt">Conta cancelada pela corretora: o sistema mostra o aviso e fica so leitura.</param>
public sealed record LegalStatusDto(string Version, bool NeedsAcceptance, DateTimeOffset? AcceptedAt, string? AcceptedBy, DateTimeOffset? CanceledAt = null);

/// <summary>A corretora atual ja aceitou a versao vigente? (So o administrador aceita, em nome da corretora.)</summary>
public sealed record GetLegalStatusQuery : IQuery<LegalStatusDto>;

public sealed class GetLegalStatusHandler(ITenantContext tenant, ITenantRepository tenants, ILegalAcceptanceRepository legal) : IQueryHandler<GetLegalStatusQuery, LegalStatusDto>
{
    public async ValueTask<LegalStatusDto> Handle(GetLegalStatusQuery q, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id)
        {
            return new LegalStatusDto(LegalDocuments.CurrentVersion, false, null, null);
        }

        var last = await legal.LatestAsync(id, ct);
        var current = last?.Version == LegalDocuments.CurrentVersion;
        var canceledAt = (await tenants.GetByIdAsync(id, ct))?.CanceledAt;
        return new LegalStatusDto(LegalDocuments.CurrentVersion, !current, current ? last!.AcceptedAt : null, current ? last!.Email : null, canceledAt);
    }
}

public sealed record AcceptLegalCommand(string? Ip, string? UserAgent) : ICommand<Result>;

public sealed class AcceptLegalHandler(
    ITenantContext tenant, ICurrentUser current, IUserRepository users, ILegalAcceptanceRepository legal, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<AcceptLegalCommand, Result>
{
    public async ValueTask<Result> Handle(AcceptLegalCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id || current.UserId is not { } userId || await users.GetByIdAsync(userId, ct) is not { } user)
        {
            return Error.Forbidden("Legal.NoTenant", "Só o administrador da corretora aceita os termos.");
        }

        legal.Add(LegalAcceptance.Create(id, user.Id, user.Email, "sistema", time.GetUtcNow(), c.Ip, c.UserAgent));
        audit.Write("legal.accept", id, $"versão {LegalDocuments.CurrentVersion} por {user.Email}");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Exportar e cancelar ----------

public sealed record AccountExport(byte[] Data, string FileName);

public sealed record ExportAccountQuery : IQuery<Result<AccountExport>>;

public sealed class ExportAccountHandler(ITenantContext tenant, ITenantRepository tenants, IAccountExporter exporter, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : IQueryHandler<ExportAccountQuery, Result<AccountExport>>
{
    public async ValueTask<Result<AccountExport>> Handle(ExportAccountQuery q, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id || await tenants.GetByIdAsync(id, ct) is not { } t)
        {
            return Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
        }

        var data = await exporter.ExportAsync(id, t.Name, ct);
        audit.Write("account.export", id, $"{data.Length / 1024} KB");
        await uow.SaveChangesAsync(ct);
        return new AccountExport(data, $"vitta-{t.Slug}-{time.Today():yyyy-MM-dd}.zip");
    }
}

/// <param name="ConfirmName">Nome da corretora digitado de novo (evita cancelar sem querer).</param>
public sealed record CancelAccountCommand(string? Reason, string ConfirmName) : ICommand<Result>;

public sealed class CancelAccountHandler(
    ITenantContext tenant, ITenantRepository tenants, IBillingRepository billing, ISender sender, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<CancelAccountCommand, Result>
{
    public async ValueTask<Result> Handle(CancelAccountCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not { } id || await tenants.GetByIdAsync(id, ct) is not { } t)
        {
            return Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
        }

        if (!string.Equals((c.ConfirmName ?? string.Empty).Trim(), t.Name.Trim(), StringComparison.CurrentCultureIgnoreCase))
        {
            return Error.Validation("Account.Confirm", "Digite o nome da corretora exatamente como aparece para confirmar.");
        }

        if (t.IsCanceled)
        {
            return Error.Conflict("Account.Canceled", "A conta já está cancelada.");
        }

        if (await billing.GetSubscriptionAsync(id, ct) is { Status: not SubscriptionStatus.Canceled })
        {
            var canceled = await sender.Send(new CancelSubscriptionCommand(id, c.Reason ?? "cancelada pela corretora"), ct);
            if (canceled.IsFailure)
            {
                return canceled;
            }
        }

        t.Cancel(c.Reason, time.GetUtcNow());
        audit.Write("account.cancel", id, string.IsNullOrWhiteSpace(c.Reason) ? "pela corretora" : $"pela corretora: {c.Reason.Trim()}");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Equipe da Vitta reabre uma conta cancelada (a cobranca e reativada no painel de assinatura).</summary>
public sealed record ReactivateTenantCommand(Guid TenantId) : ICommand<Result>;

public sealed class ReactivateTenantHandler(ITenantRepository tenants, AuditLog audit, IUnitOfWork uow) : ICommandHandler<ReactivateTenantCommand, Result>
{
    public async ValueTask<Result> Handle(ReactivateTenantCommand c, CancellationToken ct)
    {
        if (await tenants.GetByIdAsync(c.TenantId, ct) is not { } t)
        {
            return Error.NotFound("Tenant.NotFound", "Corretora não encontrada.");
        }

        t.Reactivate();
        audit.Write("account.reactivate", t.Id);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
