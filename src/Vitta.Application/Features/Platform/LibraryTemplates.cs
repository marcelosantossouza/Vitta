using Mediator;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Platform;
using Vitta.Application.Features.Imports;
using Vitta.Domain.Common;
using Vitta.Domain.Imports;
using Vitta.Domain.Insurers;
using Vitta.Domain.Platform;

namespace Vitta.Application.Features.Platform;

// Biblioteca de modelos de planilha da Vitta: a equipe monta uma vez (ex.: carteira da MAG) e todas as corretoras usam.

public sealed record LibraryTemplateDto(
    Guid Id, string Name, ImportTemplateKind Kind, Guid? InsurerId, string? InsurerName, string? SheetName, int HeaderRow,
    IReadOnlyList<ColumnMapping> Columns, string? Notes, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt);

internal static class LibraryMapping
{
    public static LibraryTemplateDto ToDto(this LibraryTemplate t, IReadOnlyDictionary<Guid, string> insurers) => new(
        t.Id, t.Name, t.Kind, t.InsurerId, t.InsurerId is { } id ? insurers.GetValueOrDefault(id) : null, t.SheetName, t.HeaderRow, t.Columns, t.Notes,
        t.IsActive, t.CreatedAt, t.UpdatedAt);

    /// <summary>Como a corretora enxerga o modelo da biblioteca (marcado como da Vitta, so leitura).</summary>
    public static ImportTemplateDto ToTenantDto(this LibraryTemplate t, IReadOnlyDictionary<Guid, string> insurers) => new(
        t.Id, t.Name, t.Kind, t.InsurerId, t.InsurerId is { } id ? insurers.GetValueOrDefault(id) : null, t.SheetName, t.HeaderRow, t.Columns,
        false, t.Notes, t.CreatedAt, null, IsLibrary: true);

    public static async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(this IInsurerRepository insurers, CancellationToken ct) =>
        (await insurers.ListInfoAsync(true, ct)).ToDictionary(i => i.Id, i => i.Name);
}

public sealed record GetLibraryTemplatesQuery(ImportTemplateKind? Kind) : IQuery<IReadOnlyList<LibraryTemplateDto>>;

public sealed class GetLibraryTemplatesHandler(ILibraryTemplateRepository repo, IInsurerRepository insurers)
    : IQueryHandler<GetLibraryTemplatesQuery, IReadOnlyList<LibraryTemplateDto>>
{
    public async ValueTask<IReadOnlyList<LibraryTemplateDto>> Handle(GetLibraryTemplatesQuery q, CancellationToken ct)
    {
        var names = await insurers.NamesAsync(ct);
        return (await repo.ListAsync(q.Kind, true, ct)).Select(t => t.ToDto(names)).ToList();
    }
}

public sealed record GetLibraryTemplateQuery(Guid Id) : IQuery<Result<LibraryTemplateDto>>;

public sealed class GetLibraryTemplateHandler(ILibraryTemplateRepository repo, IInsurerRepository insurers)
    : IQueryHandler<GetLibraryTemplateQuery, Result<LibraryTemplateDto>>
{
    public async ValueTask<Result<LibraryTemplateDto>> Handle(GetLibraryTemplateQuery q, CancellationToken ct) =>
        await repo.GetByIdAsync(q.Id, ct) is { } t ? t.ToDto(await insurers.NamesAsync(ct)) : ImportTemplateErrors.NotFound(q.Id);
}

public sealed record SaveLibraryTemplateCommand(
    Guid? Id, string Name, ImportTemplateKind Kind, Guid? InsurerId, string? SheetName, int HeaderRow, IReadOnlyList<ColumnMapping> Columns, string? Notes)
    : ICommand<Result<Guid>>;

public sealed class SaveLibraryTemplateHandler(ILibraryTemplateRepository repo, IInsurerRepository insurers, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<SaveLibraryTemplateCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(SaveLibraryTemplateCommand c, CancellationToken ct)
    {
        if (c.InsurerId is { } insurerId && await insurers.GetByIdAsync(insurerId, ct) is null)
        {
            return Insurer.NotFound(insurerId);
        }

        if (await repo.NameExistsAsync(c.Kind, c.Name ?? string.Empty, c.Id, ct))
        {
            return ImportTemplateErrors.NameAlreadyExists;
        }

        LibraryTemplate template;
        if (c.Id is { } id)
        {
            if (await repo.GetByIdAsync(id, ct) is not { } existing)
            {
                return ImportTemplateErrors.NotFound(id);
            }

            if (existing.Kind != c.Kind)
            {
                return ImportTemplateErrors.WrongKind;
            }

            if (existing.Update(c.Name ?? string.Empty, c.InsurerId, c.SheetName, c.HeaderRow, c.Columns ?? [], c.Notes) is { IsFailure: true } r)
            {
                return r.Error;
            }

            template = existing;
        }
        else
        {
            var created = LibraryTemplate.Create(c.Name ?? string.Empty, c.Kind, c.InsurerId, c.SheetName, c.HeaderRow, c.Columns ?? [], c.Notes);
            if (created.IsFailure)
            {
                return created.Error;
            }

            template = created.Value;
            repo.Add(template);
        }

        audit.Write(c.Id is null ? "library.create" : "library.update", null, template.Name);
        await uow.SaveChangesAsync(ct);
        return template.Id;
    }
}

public sealed record SetLibraryTemplateActiveCommand(Guid Id, bool Active) : ICommand<Result>;

public sealed class SetLibraryTemplateActiveHandler(ILibraryTemplateRepository repo, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<SetLibraryTemplateActiveCommand, Result>
{
    public async ValueTask<Result> Handle(SetLibraryTemplateActiveCommand c, CancellationToken ct)
    {
        if (await repo.GetByIdAsync(c.Id, ct) is not { } t)
        {
            return ImportTemplateErrors.NotFound(c.Id);
        }

        t.SetActive(c.Active);
        audit.Write(c.Active ? "library.activate" : "library.deactivate", null, t.Name);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record DeleteLibraryTemplateCommand(Guid Id) : ICommand<Result>;

public sealed class DeleteLibraryTemplateHandler(ILibraryTemplateRepository repo, AuditLog audit, IUnitOfWork uow)
    : ICommandHandler<DeleteLibraryTemplateCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteLibraryTemplateCommand c, CancellationToken ct)
    {
        if (await repo.GetByIdAsync(c.Id, ct) is not { } t)
        {
            return ImportTemplateErrors.NotFound(c.Id);
        }

        repo.Remove(t);
        audit.Write("library.delete", null, t.Name);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ---------- Corretora: copia propria de um modelo da Vitta ----------

public sealed record CopyLibraryTemplateCommand(Guid Id) : ICommand<Result<Guid>>;

public sealed class CopyLibraryTemplateHandler(ILibraryTemplateRepository library, IImportTemplateRepository templates, IUnitOfWork uow)
    : ICommandHandler<CopyLibraryTemplateCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CopyLibraryTemplateCommand c, CancellationToken ct)
    {
        if (await library.GetByIdAsync(c.Id, ct) is not { IsActive: true } source)
        {
            return ImportTemplateErrors.NotFound(c.Id);
        }

        var name = $"{source.Name} (cópia)";
        for (var n = 2; await templates.NameExistsAsync(source.Kind, name, null, ct); n++)
        {
            name = $"{source.Name} (cópia {n})";
        }

        var copy = source.ToTemplate(name);
        templates.Add(copy);
        await uow.SaveChangesAsync(ct);
        return copy.Id;
    }
}

/// <summary>Modelo para importar: da corretora ou, se nao for dela, um modelo ativo da biblioteca da Vitta.</summary>
public sealed class ImportTemplateSource(IImportTemplateRepository templates, ILibraryTemplateRepository library)
{
    public async Task<ImportTemplate?> GetAsync(Guid id, CancellationToken ct) =>
        await templates.GetByIdAsync(id, ct) ?? (await library.GetByIdAsync(id, ct) is { IsActive: true } lib ? lib.ToTemplate() : null);
}
