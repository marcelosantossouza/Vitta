using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Common;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Policies;
using Vitta.Domain.Portfolio;

namespace Vitta.Application.Features.Portfolio;

// Ocorrencias da carteira: o corretor explica saidas e mudancas de cliente (categoria + descricao), antes ou depois de importar.

public sealed record PortfolioOccurrenceDto(
    Guid Id, Guid? ClientId, string HolderName, string? HolderCpf, Guid? InsurerId, string? InsurerName, string? PolicyNumber, Guid? PolicyId,
    Guid? PortfolioChangeId, DateOnly ReferenceMonth, OccurrenceCategory Category, OccurrenceImpact Impact, string? Description,
    DateOnly? ExpectedReturnMonth, decimal? ExpectedRevenue, Guid? ReplacementPolicyId, string? ReplacementPolicyNumber,
    string? MarkedByName, DateTimeOffset CreatedAt, string? UpdatedByName, DateTimeOffset? UpdatedAt)
{
    public static PortfolioOccurrenceDto From(PortfolioOccurrence o, string? insurerName) => new(
        o.Id, o.ClientId, o.HolderName, o.HolderCpf, o.InsurerId, insurerName, o.PolicyNumber, o.PolicyId, o.PortfolioChangeId, o.ReferenceMonth,
        o.Category, o.Impact, o.Description, o.ExpectedReturnMonth, o.ExpectedRevenue, o.ReplacementPolicyId, o.ReplacementPolicyNumber,
        o.MarkedByName, o.CreatedAt, o.UpdatedByName, o.UpdatedAt);
}

/// <summary>Resumo da ocorrencia que explica uma saida/mudanca (vai junto da mudanca na importacao e no painel).</summary>
public sealed record OccurrenceSummaryDto(
    Guid Id, OccurrenceCategory Category, OccurrenceImpact Impact, string? Description, DateOnly? ExpectedReturnMonth, decimal? ExpectedRevenue,
    string? ReplacementPolicyNumber, string? MarkedByName, DateTimeOffset CreatedAt)
{
    public static OccurrenceSummaryDto From(PortfolioOccurrence o) => new(
        o.Id, o.Category, o.Impact, o.Description, o.ExpectedReturnMonth, o.ExpectedRevenue, o.ReplacementPolicyNumber, o.MarkedByName, o.CreatedAt);
}

public interface IOccurrenceQueries
{
    /// <summary>Ocorrencias do cliente (pelo id ou pelo CPF, para as marcadas antes do cadastro), mais recentes primeiro.</summary>
    Task<IReadOnlyList<PortfolioOccurrenceDto>> ListByClientAsync(Guid clientId, CancellationToken ct = default);
    Task<PortfolioOccurrenceDto?> GetAsync(Guid id, CancellationToken ct = default);
}

public sealed record GetClientOccurrencesQuery(Guid ClientId) : IQuery<IReadOnlyList<PortfolioOccurrenceDto>>;

public sealed class GetClientOccurrencesHandler(IOccurrenceQueries queries) : IQueryHandler<GetClientOccurrencesQuery, IReadOnlyList<PortfolioOccurrenceDto>>
{
    public async ValueTask<IReadOnlyList<PortfolioOccurrenceDto>> Handle(GetClientOccurrencesQuery q, CancellationToken ct) =>
        await queries.ListByClientAsync(q.ClientId, ct);
}

/// <summary>Campos editaveis (os mesmos na criacao e na edicao).</summary>
public sealed record OccurrenceInput(
    OccurrenceCategory Category, OccurrenceImpact? Impact, string? Description, DateOnly? ReferenceMonth, DateOnly? ExpectedReturnMonth,
    decimal? ExpectedRevenue, Guid? ReplacementPolicyId, string? ReplacementPolicyNumber);

/// <summary>
/// Marca uma ocorrencia. Depois de importar: <paramref name="PortfolioChangeId"/> (a saida/mudanca da importacao).
/// Antes de importar: <paramref name="ClientId"/> e, opcionalmente, a apolice.
/// </summary>
public sealed record CreateOccurrenceCommand(Guid? PortfolioChangeId, Guid? ClientId, Guid? PolicyId, OccurrenceInput Input) : ICommand<Result<PortfolioOccurrenceDto>>;

internal sealed class CreateOccurrenceValidator : AbstractValidator<CreateOccurrenceCommand>
{
    public CreateOccurrenceValidator()
    {
        RuleFor(x => x).Must(x => x.PortfolioChangeId is not null || x.ClientId is not null).WithMessage(OccurrenceErrors.TargetRequired.Message);
        RuleFor(x => x.Input.Description).MaximumLength(PortfolioOccurrence.MaxDescription).WithName("Descrição");
    }
}

public sealed class CreateOccurrenceHandler(
    IPortfolioOccurrenceRepository occurrences, IPortfolioImportRepository imports, IClientRepository clients, IPolicyRepository policies,
    IUserRepository users, ICurrentUser currentUser, IOccurrenceQueries queries, IUnitOfWork uow, TimeProvider time)
    : ICommandHandler<CreateOccurrenceCommand, Result<PortfolioOccurrenceDto>>
{
    public async ValueTask<Result<PortfolioOccurrenceDto>> Handle(CreateOccurrenceCommand c, CancellationToken ct)
    {
        OccurrenceTarget target;
        DateOnly defaultMonth;
        if (c.PortfolioChangeId is { } changeId)
        {
            var info = await imports.GetChangeAsync(changeId, ct);
            if (info is null)
            {
                return OccurrenceErrors.ChangeNotFound;
            }

            if (await occurrences.ExistsForChangeAsync(changeId, ct))
            {
                return OccurrenceErrors.AlreadyExplained;
            }

            var change = info.Change;
            Guid? clientId = change.HolderCpf is { } cpf && (await clients.IdsByCpfAsync(ct)).TryGetValue(cpf, out var id) ? id : null;
            target = new OccurrenceTarget(clientId, change.HolderName, change.HolderCpf, info.InsurerId, change.PolicyNumber, null, change.Id);
            defaultMonth = info.Month;
        }
        else
        {
            var client = await clients.GetByIdAsync(c.ClientId!.Value, ct);
            if (client is null)
            {
                return ClientErrors.NotFound(c.ClientId.Value);
            }

            Policy? policy = null;
            if (c.PolicyId is { } policyId)
            {
                policy = await policies.GetByIdAsync(policyId, ct);
                if (policy is null || policy.ClientId != client.Id)
                {
                    return PolicyErrors.NotFound(policyId);
                }
            }

            target = new OccurrenceTarget(client.Id, client.FullName, client.Cpf.Value, policy?.InsurerId, policy?.PolicyNumber, policy?.Id, null);
            defaultMonth = PortfolioImport.FirstDayOf(time.Today());
        }

        var details = await OccurrenceDetailsFactory.BuildAsync(c.Input, defaultMonth, policies, ct);
        if (details.IsFailure)
        {
            return details.Error;
        }

        var userId = currentUser.UserId;
        var userName = userId is { } uid ? (await users.GetByIdAsync(uid, ct))?.Name : null;
        var occurrence = PortfolioOccurrence.Create(target, details.Value, userId, userName);
        if (occurrence.IsFailure)
        {
            return occurrence.Error;
        }

        occurrences.Add(occurrence.Value);
        await uow.SaveChangesAsync(ct);
        return (await queries.GetAsync(occurrence.Value.Id, ct))!;
    }
}

public sealed record UpdateOccurrenceCommand(Guid Id, OccurrenceInput Input) : ICommand<Result<PortfolioOccurrenceDto>>;

internal sealed class UpdateOccurrenceValidator : AbstractValidator<UpdateOccurrenceCommand>
{
    public UpdateOccurrenceValidator() =>
        RuleFor(x => x.Input.Description).MaximumLength(PortfolioOccurrence.MaxDescription).WithName("Descrição");
}

public sealed class UpdateOccurrenceHandler(
    IPortfolioOccurrenceRepository occurrences, IPolicyRepository policies, IUserRepository users, ICurrentUser currentUser,
    IOccurrenceQueries queries, IUnitOfWork uow) : ICommandHandler<UpdateOccurrenceCommand, Result<PortfolioOccurrenceDto>>
{
    public async ValueTask<Result<PortfolioOccurrenceDto>> Handle(UpdateOccurrenceCommand c, CancellationToken ct)
    {
        var occurrence = await occurrences.GetByIdAsync(c.Id, ct);
        if (occurrence is null)
        {
            return OccurrenceErrors.NotFound;
        }

        var details = await OccurrenceDetailsFactory.BuildAsync(c.Input, occurrence.ReferenceMonth, policies, ct);
        if (details.IsFailure)
        {
            return details.Error;
        }

        var userName = currentUser.UserId is { } uid ? (await users.GetByIdAsync(uid, ct))?.Name : null;
        var updated = occurrence.Update(details.Value, userName);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await uow.SaveChangesAsync(ct);
        return (await queries.GetAsync(occurrence.Id, ct))!;
    }
}

public sealed record DeleteOccurrenceCommand(Guid Id) : ICommand<Result>;

public sealed class DeleteOccurrenceHandler(IPortfolioOccurrenceRepository occurrences, IUnitOfWork uow) : ICommandHandler<DeleteOccurrenceCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteOccurrenceCommand c, CancellationToken ct)
    {
        var occurrence = await occurrences.GetByIdAsync(c.Id, ct);
        if (occurrence is null)
        {
            return OccurrenceErrors.NotFound;
        }

        occurrences.Remove(occurrence);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal static class OccurrenceDetailsFactory
{
    /// <summary>Monta os detalhes; a apolice nova escolhida do cadastro preenche o numero.</summary>
    public static async Task<Result<OccurrenceDetails>> BuildAsync(OccurrenceInput i, DateOnly defaultMonth, IPolicyRepository policies, CancellationToken ct)
    {
        var replacementNumber = i.ReplacementPolicyNumber;
        if (i.ReplacementPolicyId is { } replacementId)
        {
            var replacement = await policies.GetByIdAsync(replacementId, ct);
            if (replacement is null)
            {
                return PolicyErrors.NotFound(replacementId);
            }

            replacementNumber = replacement.PolicyNumber;
        }

        return new OccurrenceDetails(i.Category, i.Impact, i.Description, i.ReferenceMonth ?? defaultMonth, i.ExpectedReturnMonth, i.ExpectedRevenue,
            i.ReplacementPolicyId, replacementNumber);
    }
}
