using System.Globalization;
using System.Net;
using System.Text;
using Mediator;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Common;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Domain.Tenants;

namespace Vitta.Application.Features.Platform;

// Propostas (#21): a equipe da Vitta preenche um formulario curto, o porte e classificado sozinho, o plano e o preco sao
// sugeridos (ajustaveis) e a proposta vira uma pagina com link + PDF, enviada por e-mail e WhatsApp. Aceitar cria a
// corretora com teste gratis.

public interface IProposalRepository
{
    Task<Proposal?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Proposal?> GetByTokenAsync(string token, CancellationToken ct = default);
    Task<IReadOnlyList<Proposal>> ListAsync(CancellationToken ct = default);
    Task<int> CountInYearAsync(int year, CancellationToken ct = default);
    void Add(Proposal proposal);
}

/// <summary>Gera o PDF da proposta (Infrastructure).</summary>
public interface IProposalPdfRenderer
{
    byte[] Render(ProposalDocument document);
}

/// <summary>Tudo o que a pagina publica e o PDF mostram.</summary>
public sealed record ProposalDocument(
    string Number, string BrokerName, string ContactName, PlanDefinition Plan, ProposalTerms Terms, IReadOnlyList<string> ModuleLabels,
    string PolicyLimit, DateOnly ValidUntil, DateOnly IssuedOn, int ActivePolicies, int Users, string? Link);

public static class ProposalMath
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Money(decimal value) =>
        value == decimal.Truncate(value) ? "R$ " + value.ToString("N0", PtBr) : value.ToString("C", PtBr);

    public static string PolicyLimit(PlanCatalog catalog, PlanDefinition plan)
    {
        if (plan.MaxPolicies is { } max)
        {
            return $"até {max.ToString("N0", PtBr)} apólices ativas";
        }

        var previous = catalog.Plans.Where(p => p.Tier < plan.Tier).OrderByDescending(p => p.Tier).FirstOrDefault();
        return previous?.MaxPolicies is { } prev ? $"acima de {prev.ToString("N0", PtBr)} apólices ativas" : "apólices ilimitadas";
    }

    /// <summary>Endereco da corretora a partir do nome (sem acento, minusculas, hifens).</summary>
    public static string Slugify(string name)
    {
        var normalized = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var c = char.ToLowerInvariant(ch);
            sb.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-');
        }

        var slug = string.Join('-', sb.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        if (slug.Length > 36)
        {
            slug = slug[..36].TrimEnd('-');
        }

        return slug.Length < 3 ? $"corretora-{slug}".TrimEnd('-') : slug;
    }
}

// ---------- Sugestao ----------

public sealed record ProposalSuggestionDto(PlanTier ClassifiedTier, string ClassifiedName, ProposalTerms Terms, string PlanName, IReadOnlyList<string> Reasons);

public sealed record SuggestProposalQuery(ProposalLead Lead) : IQuery<ProposalSuggestionDto>;

public sealed class SuggestProposalHandler(PlanCatalogProvider catalogs) : IQueryHandler<SuggestProposalQuery, ProposalSuggestionDto>
{
    public async ValueTask<ProposalSuggestionDto> Handle(SuggestProposalQuery q, CancellationToken ct) => Suggest(await catalogs.GetAsync(ct), q.Lead);

    public static ProposalSuggestionDto Suggest(PlanCatalog catalog, ProposalLead lead)
    {
        var users = Math.Max(1, lead.Users);
        var classified = catalog.Classify(Math.Max(0, lead.ActivePolicies), users);
        var reasons = new List<string>
        {
            $"{lead.ActivePolicies.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} apólices ativas e {users} usuário(s): porte {catalog.Get(classified).Name}.",
        };

        var tier = classified;
        if (lead.WantsSocial && !catalog.Get(tier).Modules.Contains(TenantModule.SocialAi))
        {
            var withSocial = catalog.Plans.OrderBy(p => p.Tier).FirstOrDefault(p => p.Tier > tier && p.Modules.Contains(TenantModule.SocialAi));
            if (withSocial is not null)
            {
                tier = withSocial.Tier;
                reasons.Add($"Quer redes sociais com IA: só no plano {withSocial.Name}.");
            }
        }

        var plan = catalog.Get(tier);
        if (lead.WantsAi)
        {
            reasons.Add($"Análise da carteira com IA {(plan.AnalysisFrequency == AnalysisFrequency.Monthly ? "mensal" : "semanal")} no plano {plan.Name}.");
        }

        var founder = tier == catalog.FounderTier;
        if (founder)
        {
            reasons.Add($"Preço de fundador: {ProposalMath.Money(catalog.FounderPrice)}/mês garantido por {catalog.FounderMonths} meses.");
        }

        var extra = Math.Max(0, users - plan.IncludedUsers);
        if (extra > 0)
        {
            reasons.Add($"{extra} usuário(s) além dos {plan.IncludedUsers} incluídos.");
        }

        var terms = new ProposalTerms(tier, BillingCycle.Monthly, founder ? catalog.FounderPrice : plan.MonthlyPrice, extra, plan.ExtraUserPrice,
            plan.SetupFee, founder, founder ? catalog.FounderMonths : 0, catalog.AnnualMonthsCharged, catalog.TrialDays, null);
        return new ProposalSuggestionDto(classified, catalog.Get(classified).Name, terms, plan.Name, reasons);
    }
}

// ---------- Lista e detalhe ----------

/// <param name="Expired">Venceu sem resposta.</param>
public sealed record ProposalListItemDto(
    Guid Id, string Number, string BrokerName, string ContactName, string Email, string? Phone, PlanTier Tier, string PlanName, BillingCycle Cycle,
    decimal MonthlyTotal, bool Founder, ProposalStatus Status, bool Expired, DateOnly ValidUntil, DateTimeOffset CreatedAt, DateTimeOffset? SentAt,
    DateTimeOffset? ViewedAt, DateTimeOffset? DecidedAt, Guid? TenantId);

public sealed record ProposalDto(
    ProposalListItemDto Item, ProposalLead Lead, ProposalTerms Terms, string? DeclineReason, string Link, string WhatsAppText, string CreatedBy,
    bool EmailConfigured);

public sealed record GetProposalsQuery : IQuery<IReadOnlyList<ProposalListItemDto>>;

public sealed class GetProposalsHandler(IProposalRepository proposals, PlanCatalogProvider catalogs, TimeProvider time)
    : IQueryHandler<GetProposalsQuery, IReadOnlyList<ProposalListItemDto>>
{
    public async ValueTask<IReadOnlyList<ProposalListItemDto>> Handle(GetProposalsQuery q, CancellationToken ct)
    {
        var catalog = await catalogs.GetAsync(ct);
        var today = time.Today();
        return (await proposals.ListAsync(ct)).Select(p => ProposalMapping.Item(p, catalog, today)).ToList();
    }
}

internal static class ProposalMapping
{
    public static ProposalListItemDto Item(Proposal p, PlanCatalog catalog, DateOnly today) => new(
        p.Id, p.Number, p.Lead.BrokerName, p.Lead.ContactName, p.Lead.Email, p.Lead.Phone, p.Terms.Tier, catalog.Get(p.Terms.Tier).Name, p.Terms.Cycle,
        p.Terms.MonthlyTotal, p.Terms.Founder, p.Status, p.IsExpired(today), p.ValidUntil, p.CreatedAt, p.SentAt, p.ViewedAt, p.DecidedAt, p.TenantId);

    public static string Link(IEmailSender email, string token) => $"{(email.AppUrl ?? string.Empty).TrimEnd('/')}/proposta/{token}";

    public static string WhatsAppText(Proposal p, PlanCatalog catalog, string link)
    {
        var plan = catalog.Get(p.Terms.Tier);
        var price = p.Terms.Cycle == BillingCycle.Annual
            ? $"{ProposalMath.Money(p.Terms.AnnualTotal)} por ano"
            : $"{ProposalMath.Money(p.Terms.MonthlyTotal)} por mês";
        var first = p.Lead.ContactName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? p.Lead.ContactName;
        return $"Olá, {first}! Aqui é da Vitta. Preparei a proposta para a {p.Lead.BrokerName}: plano {plan.Name}, {price}"
            + (p.Terms.Founder ? $" (preço de fundador garantido por {p.Terms.FounderMonths} meses)" : string.Empty)
            + $", com {p.Terms.TrialDays} dias de teste grátis. Veja os detalhes e aceite por aqui: {link}"
            + $" (válida até {p.ValidUntil:dd/MM/yyyy}).";
    }

    public static ProposalDocument Document(Proposal p, PlanCatalog catalog, string? link)
    {
        var plan = catalog.Get(p.Terms.Tier);
        return new ProposalDocument(p.Number, p.Lead.BrokerName, p.Lead.ContactName, plan, p.Terms, plan.Modules.Select(TenantModules.Label).ToList(),
            ProposalMath.PolicyLimit(catalog, plan), p.ValidUntil, DateOnly.FromDateTime(AppClock.ToBrazil(p.CreatedAt)), p.Lead.ActivePolicies,
            p.Lead.Users, link);
    }
}

public sealed record GetProposalQuery(Guid Id) : IQuery<Result<ProposalDto>>;

public sealed class GetProposalHandler(IProposalRepository proposals, PlanCatalogProvider catalogs, IEmailSender email, TimeProvider time)
    : IQueryHandler<GetProposalQuery, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(GetProposalQuery q, CancellationToken ct)
    {
        if (await proposals.GetByIdAsync(q.Id, ct) is not { } p)
        {
            return ProposalErrors.NotFound;
        }

        var catalog = await catalogs.GetAsync(ct);
        var link = ProposalMapping.Link(email, p.Token);
        return new ProposalDto(ProposalMapping.Item(p, catalog, time.Today()), p.Lead, p.Terms, p.DeclineReason, link,
            ProposalMapping.WhatsAppText(p, catalog, link), p.CreatedBy, email.IsConfigured);
    }
}

// ---------- Criar / editar ----------

/// <param name="ValidUntil">Nula = <see cref="Proposal.DefaultValidityDays"/> dias.</param>
public sealed record SaveProposalCommand(Guid? Id, ProposalLead Lead, ProposalTerms Terms, DateOnly? ValidUntil) : ICommand<Result<Guid>>;

public sealed class SaveProposalHandler(IProposalRepository proposals, IActorContext actor, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<SaveProposalCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(SaveProposalCommand c, CancellationToken ct)
    {
        var today = time.Today();
        var valid = c.ValidUntil ?? today.AddDays(Proposal.DefaultValidityDays);
        if (valid < today)
        {
            return Error.Validation("Proposal.InvalidValidity", "A validade não pode estar no passado.");
        }

        if (c.Id is { } id)
        {
            if (await proposals.GetByIdAsync(id, ct) is not { } existing)
            {
                return ProposalErrors.NotFound;
            }

            var updated = existing.Update(c.Lead, c.Terms, valid);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            audit.Write("proposal.update", null, $"{existing.Number} {existing.Lead.BrokerName}");
            await uow.SaveChangesAsync(ct);
            return existing.Id;
        }

        var number = $"{today.Year}-{(await proposals.CountInYearAsync(today.Year, ct) + 1):0000}";
        var created = Proposal.Create(number, c.Lead, c.Terms, valid, actor.Email);
        if (created.IsFailure)
        {
            return created.Error;
        }

        proposals.Add(created.Value);
        audit.Write("proposal.create", null, $"{number} {created.Value.Lead.BrokerName}");
        await uow.SaveChangesAsync(ct);
        return created.Value.Id;
    }
}

// ---------- Enviar ----------

/// <param name="Email">Enviar por e-mail agora; falso = so marca como enviada (o WhatsApp abre no navegador).</param>
public sealed record SendProposalCommand(Guid Id, bool Email) : ICommand<Result<ProposalSentDto>>;

public sealed record ProposalSentDto(bool Emailed, string Link, string WhatsAppText);

public sealed class SendProposalHandler(
    IProposalRepository proposals, PlanCatalogProvider catalogs, IEmailSender email, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<SendProposalCommand, Result<ProposalSentDto>>
{
    public async ValueTask<Result<ProposalSentDto>> Handle(SendProposalCommand c, CancellationToken ct)
    {
        if (await proposals.GetByIdAsync(c.Id, ct) is not { } p)
        {
            return ProposalErrors.NotFound;
        }

        if (p.Status is ProposalStatus.Accepted or ProposalStatus.Declined)
        {
            return ProposalErrors.Closed;
        }

        if (p.IsExpired(time.Today()))
        {
            return Error.Conflict("Proposal.Expired", "Esta proposta venceu. Ajuste a validade antes de enviar.");
        }

        var catalog = await catalogs.GetAsync(ct);
        var link = ProposalMapping.Link(email, p.Token);
        if (c.Email)
        {
            if (!email.IsConfigured)
            {
                return Error.Validation("Email.NotConfigured", "O e-mail da plataforma não está configurado. Envie pelo WhatsApp ou configure o SMTP.");
            }

            var doc = ProposalMapping.Document(p, catalog, link);
            try
            {
                await email.SendAsync(Message(p, doc, link), ct);
            }
            catch (EmailSendException ex)
            {
                return Error.Validation("Email.SendFailed", $"O servidor de e-mail recusou: {ex.Message}");
            }

            // O e-mail leva so o link (o PDF fica na pagina, botao "Baixar PDF"): anexo pesa e cai mais no spam.
        }

        p.MarkSent(time.GetUtcNow());
        audit.Write("proposal.send", null, $"{p.Number} {p.Lead.BrokerName} por {(c.Email ? "e-mail" : "WhatsApp")}");
        await uow.SaveChangesAsync(ct);
        return new ProposalSentDto(c.Email, link, ProposalMapping.WhatsAppText(p, catalog, link));
    }

    private static EmailMessage Message(Proposal p, ProposalDocument d, string link)
    {
        static string H(string s) => WebUtility.HtmlEncode(s);
        var price = p.Terms.Cycle == BillingCycle.Annual
            ? $"{ProposalMath.Money(p.Terms.AnnualTotal)} por ano ({p.Terms.AnnualMonthsCharged} meses pagos)"
            : $"{ProposalMath.Money(p.Terms.MonthlyTotal)} por mês";
        var html = $"""
            <div style="font-family:Arial,sans-serif;color:#1f2937;max-width:560px">
              <p>Olá, {H(p.Lead.ContactName)}!</p>
              <p>Preparamos a proposta da <strong>Vitta</strong> para a <strong>{H(p.Lead.BrokerName)}</strong>.</p>
              <p style="font-size:18px;margin:16px 0"><strong>Plano {H(d.Plan.Name)}</strong>: {H(price)}
              {(p.Terms.Founder ? $"<br><span style=\"color:#0f6e5c\">Preço de fundador garantido por {p.Terms.FounderMonths} meses</span>" : string.Empty)}</p>
              <p>Implantação: {H(p.Terms.SetupFee > 0 ? ProposalMath.Money(p.Terms.SetupFee) : "grátis")} · {p.Terms.TrialDays} dias de teste grátis com tudo liberado.</p>
              <p style="margin:24px 0"><a href="{H(link)}" style="background:#0f6e5c;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none">Ver a proposta e aceitar</a></p>
              <p style="color:#6b7280;font-size:13px">Proposta {H(p.Number)}, válida até {p.ValidUntil:dd/MM/yyyy}. Na página dá para baixar o PDF.</p>
            </div>
            """;
        var text = $"Olá, {p.Lead.ContactName}! Preparamos a proposta da Vitta para a {p.Lead.BrokerName}: plano {d.Plan.Name}, {price}. "
            + $"Veja e aceite em {link} (válida até {p.ValidUntil:dd/MM/yyyy}).";
        return new EmailMessage([p.Lead.Email], $"Proposta Vitta para a {p.Lead.BrokerName}", html, text);
    }
}

// ---------- Aceitar / recusar ----------

/// <param name="TemporaryPassword">Senha provisoria do administrador (so para a equipe da Vitta; nulo no aceite pelo link).</param>
public sealed record ProposalAcceptedDto(Guid TenantId, string Slug, string AdminEmail, string? TemporaryPassword, bool Emailed);

/// <param name="ByClient">Aceite pela pagina publica (nao devolve a senha; o acesso vai por e-mail).</param>
/// <param name="AcceptTerms">No aceite pelo link: a corretora marcou que aceita os termos (registrado com IP e navegador).</param>
public sealed record AcceptProposalCommand(Guid? Id, string? Token, bool ByClient, bool AcceptTerms = false, string? Ip = null, string? UserAgent = null)
    : ICommand<Result<ProposalAcceptedDto>>;

public sealed class AcceptProposalHandler(
    IProposalRepository proposals, ITenantRepository tenants, ISender sender, IEmailSender email, AuditLog audit, TimeProvider time, IUnitOfWork uow,
    ILegalAcceptanceRepository legal) : ICommandHandler<AcceptProposalCommand, Result<ProposalAcceptedDto>>
{
    public async ValueTask<Result<ProposalAcceptedDto>> Handle(AcceptProposalCommand c, CancellationToken ct)
    {
        var p = c.Id is { } id ? await proposals.GetByIdAsync(id, ct) : c.Token is { } token ? await proposals.GetByTokenAsync(token, ct) : null;
        if (p is null)
        {
            return ProposalErrors.NotFound;
        }

        if (p.Status is ProposalStatus.Accepted or ProposalStatus.Declined)
        {
            return ProposalErrors.Closed;
        }

        if (c.ByClient && p.IsExpired(time.Today()))
        {
            return ProposalErrors.Expired;
        }

        if (c.ByClient && !c.AcceptTerms)
        {
            return Error.Validation("Proposal.Terms", "Para aceitar, marque que leu e aceita os termos de uso, a política de privacidade e o acordo de tratamento de dados.");
        }

        // Endereco livre a partir do nome da corretora.
        if (await TenantSlugs.UniqueAsync(tenants, p.Lead.BrokerName, ct) is not { } slug)
        {
            return Error.Conflict("Proposal.SlugTaken", "Não foi possível escolher um endereço para a corretora. Crie pela tela de corretoras.");
        }

        var password = TemporaryPassword();
        var created = await sender.Send(new CreateTenantCommand(p.Lead.BrokerName, slug, p.Lead.ContactName, p.Lead.Email, password,
            TenantStatus.Trial, null, p.Terms.Tier), ct);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var tenant = (await tenants.GetByIdAsync(created.Value, ct))!;
        tenant.SetBillingCycle(p.Terms.Cycle);
        if (p.Terms.Founder)
        {
            var today = time.Today();
            tenant.SetFounder(p.Terms.MonthlyPrice, today.AddMonths(Math.Max(1, p.Terms.FounderMonths)));
        }

        p.Accept(tenant.Id, time.GetUtcNow());
        if (c.ByClient)
        {
            legal.Add(LegalAcceptance.Create(tenant.Id, tenant.PrimaryAdminUserId, p.Lead.Email, "proposta", time.GetUtcNow(), c.Ip, c.UserAgent));
        }

        audit.Write("proposal.accept", tenant.Id, $"{p.Number} {p.Lead.BrokerName}{(c.ByClient ? " (aceita pela corretora no link)" : string.Empty)}");
        await uow.SaveChangesAsync(ct);

        var emailed = false;
        if (email.IsConfigured)
        {
            var url = (email.AppUrl ?? string.Empty).TrimEnd('/');
            try
            {
                await email.SendAsync(new EmailMessage([p.Lead.Email], "Seu acesso à Vitta",
                    $"<div style=\"font-family:Arial,sans-serif\"><p>Olá, {WebUtility.HtmlEncode(p.Lead.ContactName)}! A {WebUtility.HtmlEncode(p.Lead.BrokerName)} já está na Vitta, com {p.Terms.TrialDays} dias de teste grátis.</p>"
                    + $"<p>Entre em <a href=\"{url}/entrar\">{url}/entrar</a> com o e-mail <strong>{WebUtility.HtmlEncode(p.Lead.Email)}</strong> e a senha provisória <strong>{password}</strong>. No primeiro acesso você cria a sua senha.</p></div>",
                    $"Olá, {p.Lead.ContactName}! Entre em {url}/entrar com {p.Lead.Email} e a senha provisória {password}. No primeiro acesso você cria a sua senha."), ct);
                emailed = true;
            }
            catch (EmailSendException)
            {
                emailed = false; // a equipe da Vitta ve a senha (ou gera outra no detalhe da corretora)
            }
        }

        return new ProposalAcceptedDto(tenant.Id, slug, p.Lead.Email, c.ByClient ? null : password, emailed);
    }

    private static string TemporaryPassword()
    {
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(10);
        var sb = new StringBuilder();
        for (var i = 0; i < 8; i++)
        {
            sb.Append(letters[bytes[i] % letters.Length]);
        }

        sb.Append(digits[bytes[8] % digits.Length]).Append(digits[bytes[9] % digits.Length]).Append('!');
        return sb.ToString();
    }
}

public sealed record DeclineProposalCommand(Guid? Id, string? Token, string? Reason) : ICommand<Result>;

public sealed class DeclineProposalHandler(IProposalRepository proposals, AuditLog audit, TimeProvider time, IUnitOfWork uow)
    : ICommandHandler<DeclineProposalCommand, Result>
{
    public async ValueTask<Result> Handle(DeclineProposalCommand c, CancellationToken ct)
    {
        var p = c.Id is { } id ? await proposals.GetByIdAsync(id, ct) : c.Token is { } token ? await proposals.GetByTokenAsync(token, ct) : null;
        if (p is null)
        {
            return ProposalErrors.NotFound;
        }

        var declined = p.Decline(c.Reason, time.GetUtcNow());
        if (declined.IsFailure)
        {
            return declined;
        }

        audit.Write("proposal.decline", null, $"{p.Number} {p.Lead.BrokerName}{(c.Token is not null ? " (pela corretora no link)" : string.Empty)}");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Pagina publica e PDF ----------

public sealed record PublicProposalDto(
    string Number, string BrokerName, string ContactName, PlanDefinition Plan, ProposalTerms Terms, IReadOnlyList<string> ModuleLabels, string PolicyLimit,
    DateOnly ValidUntil, DateOnly IssuedOn, ProposalStatus Status, bool Expired, int ActivePolicies, int Users, decimal MonthlyTotal, decimal AnnualTotal);

/// <param name="Preview">Equipe da Vitta conferindo: nao marca como vista.</param>
public sealed record GetPublicProposalQuery(string Token, bool Preview) : IQuery<PublicProposalDto?>;

public sealed class GetPublicProposalHandler(IProposalRepository proposals, PlanCatalogProvider catalogs, TimeProvider time, IUnitOfWork uow)
    : IQueryHandler<GetPublicProposalQuery, PublicProposalDto?>
{
    public async ValueTask<PublicProposalDto?> Handle(GetPublicProposalQuery q, CancellationToken ct)
    {
        if (await proposals.GetByTokenAsync(q.Token, ct) is not { } p)
        {
            return null;
        }

        if (!q.Preview && p.Status is ProposalStatus.Draft or ProposalStatus.Sent)
        {
            p.MarkViewed(time.GetUtcNow());
            await uow.SaveChangesAsync(ct);
        }

        var d = ProposalMapping.Document(p, await catalogs.GetAsync(ct), null);
        return new PublicProposalDto(d.Number, d.BrokerName, d.ContactName, d.Plan, d.Terms, d.ModuleLabels, d.PolicyLimit, d.ValidUntil, d.IssuedOn,
            p.Status, p.IsExpired(time.Today()), d.ActivePolicies, d.Users, p.Terms.MonthlyTotal, p.Terms.AnnualTotal);
    }
}

public sealed record GetProposalPdfQuery(Guid? Id, string? Token) : IQuery<ProposalPdfDto?>;

public sealed record ProposalPdfDto(byte[] Data, string FileName);

public sealed class GetProposalPdfHandler(IProposalRepository proposals, PlanCatalogProvider catalogs, IEmailSender email, IProposalPdfRenderer pdf)
    : IQueryHandler<GetProposalPdfQuery, ProposalPdfDto?>
{
    public async ValueTask<ProposalPdfDto?> Handle(GetProposalPdfQuery q, CancellationToken ct)
    {
        var p = q.Id is { } id ? await proposals.GetByIdAsync(id, ct) : q.Token is { } token ? await proposals.GetByTokenAsync(token, ct) : null;
        if (p is null)
        {
            return null;
        }

        var doc = ProposalMapping.Document(p, await catalogs.GetAsync(ct), ProposalMapping.Link(email, p.Token));
        return new ProposalPdfDto(pdf.Render(doc), $"proposta-vitta-{p.Number}.pdf");
    }
}
