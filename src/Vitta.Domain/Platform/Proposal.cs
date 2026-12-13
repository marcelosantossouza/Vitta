using System.Security.Cryptography;
using Vitta.Domain.Common;

namespace Vitta.Domain.Platform;

public enum ProposalStatus
{
    /// <summary>Criada (ainda nao enviada por e-mail nem WhatsApp).</summary>
    Draft = 1,
    Sent = 2,
    /// <summary>A corretora abriu o link.</summary>
    Viewed = 3,
    Accepted = 4,
    Declined = 5,
}

/// <summary>Dados que a equipe da Vitta preenche (o formulario curto).</summary>
public sealed record ProposalLead(
    string BrokerName, string ContactName, string Email, string? Phone, int ActivePolicies, int Users, string? Insurers, bool WantsAi, bool WantsSocial);

/// <summary>Condicoes da proposta (sugeridas pela classificacao, ajustaveis antes de enviar).</summary>
/// <param name="MonthlyPrice">Mensalidade do plano (ou o preco de fundador).</param>
/// <param name="ExtraUsers">Usuarios alem dos incluidos.</param>
public sealed record ProposalTerms(
    PlanTier Tier, BillingCycle Cycle, decimal MonthlyPrice, int ExtraUsers, decimal ExtraUserPrice, decimal SetupFee, bool Founder, int FounderMonths,
    int AnnualMonthsCharged, int TrialDays, string? Notes)
{
    public decimal MonthlyTotal => MonthlyPrice + ExtraUsers * ExtraUserPrice;
    public decimal AnnualTotal => MonthlyTotal * AnnualMonthsCharged;
}

/// <summary>Proposta comercial enviada pela equipe da Vitta a uma corretora (pagina publica com link + PDF).</summary>
public sealed class Proposal : AggregateRoot
{
    public const int DefaultValidityDays = 15;

    private Proposal() { } // EF

    /// <summary>Codigo do link publico (aleatorio, nao adivinhavel).</summary>
    public string Token { get; private set; } = null!;

    /// <summary>Numero amigavel (ex.: 2026-0007).</summary>
    public string Number { get; private set; } = null!;

    public ProposalLead Lead { get; private set; } = null!;
    public ProposalTerms Terms { get; private set; } = null!;
    public ProposalStatus Status { get; private set; }
    public DateOnly ValidUntil { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? ViewedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Motivo da recusa (opcional).</summary>
    public string? DeclineReason { get; private set; }

    /// <summary>Corretora criada quando a proposta foi aceita.</summary>
    public Guid? TenantId { get; private set; }

    public bool IsExpired(DateOnly today) => Status is not (ProposalStatus.Accepted or ProposalStatus.Declined) && today > ValidUntil;

    public bool IsOpen(DateOnly today) => Status is not (ProposalStatus.Accepted or ProposalStatus.Declined) && !IsExpired(today);

    public static Result<Proposal> Create(string number, ProposalLead lead, ProposalTerms terms, DateOnly validUntil, string createdBy)
    {
        var check = Validate(lead, terms);
        if (check.IsFailure)
        {
            return check.Error;
        }

        return new Proposal
        {
            Id = Guid.CreateVersion7(),
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
            Number = number,
            Lead = Clean(lead),
            Terms = terms with { Notes = string.IsNullOrWhiteSpace(terms.Notes) ? null : terms.Notes.Trim() },
            Status = ProposalStatus.Draft,
            ValidUntil = validUntil,
            CreatedBy = createdBy,
        };
    }

    public Result Update(ProposalLead lead, ProposalTerms terms, DateOnly validUntil)
    {
        if (Status is ProposalStatus.Accepted or ProposalStatus.Declined)
        {
            return ProposalErrors.Closed;
        }

        var check = Validate(lead, terms);
        if (check.IsFailure)
        {
            return check;
        }

        Lead = Clean(lead);
        Terms = terms with { Notes = string.IsNullOrWhiteSpace(terms.Notes) ? null : terms.Notes.Trim() };
        ValidUntil = validUntil;
        Touch();
        return Result.Success();
    }

    public void MarkSent(DateTimeOffset now)
    {
        SentAt = now;
        if (Status == ProposalStatus.Draft)
        {
            Status = ProposalStatus.Sent;
        }

        Touch();
    }

    public void MarkViewed(DateTimeOffset now)
    {
        if (Status is ProposalStatus.Draft or ProposalStatus.Sent)
        {
            Status = ProposalStatus.Viewed;
            ViewedAt ??= now;
            Touch();
        }
    }

    public Result Accept(Guid tenantId, DateTimeOffset now)
    {
        if (Status is ProposalStatus.Accepted or ProposalStatus.Declined)
        {
            return ProposalErrors.Closed;
        }

        Status = ProposalStatus.Accepted;
        TenantId = tenantId;
        DecidedAt = now;
        Touch();
        return Result.Success();
    }

    public Result Decline(string? reason, DateTimeOffset now)
    {
        if (Status is ProposalStatus.Accepted or ProposalStatus.Declined)
        {
            return ProposalErrors.Closed;
        }

        Status = ProposalStatus.Declined;
        DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()[..Math.Min(reason.Trim().Length, 500)];
        DecidedAt = now;
        Touch();
        return Result.Success();
    }

    private static ProposalLead Clean(ProposalLead l) => l with
    {
        BrokerName = l.BrokerName.Trim(),
        ContactName = l.ContactName.Trim(),
        Email = l.Email.Trim().ToLowerInvariant(),
        Phone = string.IsNullOrWhiteSpace(l.Phone) ? null : l.Phone.Trim(),
        Insurers = string.IsNullOrWhiteSpace(l.Insurers) ? null : l.Insurers.Trim(),
    };

    private static Result Validate(ProposalLead l, ProposalTerms t)
    {
        if (string.IsNullOrWhiteSpace(l.BrokerName) || l.BrokerName.Trim().Length > 120)
        {
            return Error.Validation("Proposal.InvalidBroker", "Informe o nome da corretora (até 120 caracteres).");
        }

        if (string.IsNullOrWhiteSpace(l.ContactName) || l.ContactName.Trim().Length > 120)
        {
            return Error.Validation("Proposal.InvalidContact", "Informe o nome do contato.");
        }

        if (string.IsNullOrWhiteSpace(l.Email) || !l.Email.Contains('@') || l.Email.Length > 200)
        {
            return Error.Validation("Proposal.InvalidEmail", "Informe um e-mail válido.");
        }

        if (l.ActivePolicies < 0 || l.Users < 1 || (l.Insurers?.Length ?? 0) > 500 || (l.Phone?.Length ?? 0) > 30)
        {
            return Error.Validation("Proposal.InvalidLead", "Confira apólices (0 ou mais), usuários (1 ou mais) e seguradoras.");
        }

        if (!Enum.IsDefined(t.Tier) || !Enum.IsDefined(t.Cycle) || t.MonthlyPrice < 0 || t.SetupFee < 0 || t.ExtraUsers < 0 || t.ExtraUserPrice < 0
            || t.AnnualMonthsCharged is < 1 or > 12 || t.TrialDays is < 0 or > 90 || t.FounderMonths is < 0 or > 60 || (t.Notes?.Length ?? 0) > 2000)
        {
            return Error.Validation("Proposal.InvalidTerms", "Confira plano, preços (não podem ser negativos) e observações (até 2.000 caracteres).");
        }

        return Result.Success();
    }
}

public static class ProposalErrors
{
    public static readonly Error NotFound = Error.NotFound("Proposal.NotFound", "Proposta não encontrada.");
    public static readonly Error Closed = Error.Conflict("Proposal.Closed", "Esta proposta já foi aceita ou recusada.");
    public static readonly Error Expired = Error.Conflict("Proposal.Expired", "Esta proposta venceu. Peça uma nova à equipe da Vitta.");
}
