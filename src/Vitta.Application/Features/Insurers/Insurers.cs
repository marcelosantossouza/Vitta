using FluentValidation;
using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Domain.Common;
using Vitta.Domain.Insurers;

namespace Vitta.Application.Features.Insurers;

/// <param name="LogoUrl">Logo publico (com versao para o cache); nulo = mostrar a sigla.</param>
public sealed record InsurerDto(Guid Id, string Code, string Name, bool IsActive = true, string? LogoUrl = null)
{
    public static InsurerDto From(InsurerInfo i) =>
        new(i.Id, i.Code, i.Name, i.IsActive, i.HasLogo ? $"/api/public/insurers/{i.Id}/logo?v={i.LogoVersion}" : null);
}

/// <param name="IncludeInactive">Area da Vitta: mostra tambem as desativadas.</param>
public sealed record GetInsurersQuery(bool IncludeInactive = false) : IQuery<IReadOnlyList<InsurerDto>>;

public sealed class GetInsurersHandler(IInsurerRepository insurers) : IQueryHandler<GetInsurersQuery, IReadOnlyList<InsurerDto>>
{
    public async ValueTask<IReadOnlyList<InsurerDto>> Handle(GetInsurersQuery query, CancellationToken ct) =>
        (await insurers.ListInfoAsync(query.IncludeInactive, ct)).Select(InsurerDto.From).ToList();
}

// ---------- Editar, ativar/desativar, logo (area da Vitta) ----------

public sealed record UpdateInsurerCommand(Guid Id, string Name, bool IsActive) : ICommand<Result>;

public sealed class UpdateInsurerHandler(IInsurerRepository insurers, Platform.AuditLog audit, IUnitOfWork uow) : ICommandHandler<UpdateInsurerCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateInsurerCommand c, CancellationToken ct)
    {
        if (await insurers.GetByIdAsync(c.Id, ct) is not { } insurer)
        {
            return Insurer.NotFound(c.Id);
        }

        if (insurer.Rename(c.Name) is { IsFailure: true } r)
        {
            return r;
        }

        if (c.IsActive)
        {
            insurer.Activate();
        }
        else
        {
            insurer.Deactivate();
        }

        audit.Write("insurer.update", null, $"{insurer.Code}: {insurer.Name} ({(c.IsActive ? "ativa" : "desativada")})");
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <param name="Data">Nulo/vazio remove o logo.</param>
public sealed record SetInsurerLogoCommand(Guid Id, byte[]? Data, string? ContentType) : ICommand<Result>;

public sealed class SetInsurerLogoHandler(IInsurerRepository insurers, Platform.AuditLog audit, IUnitOfWork uow) : ICommandHandler<SetInsurerLogoCommand, Result>
{
    public async ValueTask<Result> Handle(SetInsurerLogoCommand c, CancellationToken ct)
    {
        if (await insurers.GetByIdAsync(c.Id, ct) is not { } insurer)
        {
            return Insurer.NotFound(c.Id);
        }

        if (insurer.SetLogo(c.Data, c.ContentType) is { IsFailure: true } r)
        {
            return r;
        }

        audit.Write("insurer.logo", null, insurer.Code);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record InsurerLogo(byte[] Data, string ContentType);

public sealed record GetInsurerLogoQuery(Guid Id) : IQuery<InsurerLogo?>;

public sealed class GetInsurerLogoHandler(IInsurerRepository insurers) : IQueryHandler<GetInsurerLogoQuery, InsurerLogo?>
{
    public async ValueTask<InsurerLogo?> Handle(GetInsurerLogoQuery q, CancellationToken ct) =>
        await insurers.GetByIdAsync(q.Id, ct) is { Logo: { } data, LogoContentType: { } type } ? new InsurerLogo(data, type) : null;
}

public sealed record CreateInsurerCommand(string Code, string Name) : ICommand<Result<Guid>>;

internal sealed class CreateInsurerValidator : AbstractValidator<CreateInsurerCommand>
{
    public CreateInsurerValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$").WithName("Código");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120).WithName("Nome");
    }
}

public sealed class CreateInsurerHandler(IInsurerRepository insurers, IUnitOfWork uow) : ICommandHandler<CreateInsurerCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateInsurerCommand c, CancellationToken ct)
    {
        var insurer = Insurer.Create(c.Code, c.Name);
        if (await insurers.CodeExistsAsync(insurer.Code, ct))
        {
            return Insurer.CodeAlreadyExists;
        }

        insurers.Add(insurer);
        await uow.SaveChangesAsync(ct);
        return insurer.Id;
    }
}
