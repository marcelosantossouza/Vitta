using Vitta.Domain.Common;
using Vitta.Domain.Imports;

namespace Vitta.Domain.Platform;

/// <summary>
/// Modelo de planilha da biblioteca da Vitta (ex.: carteira da MAG, que e igual para todas as corretoras). A corretora
/// usa direto ou faz uma copia propria para ajustar. Mesmas regras de um <see cref="ImportTemplate"/>.
/// </summary>
public sealed class LibraryTemplate : AggregateRoot
{
    private readonly List<ColumnMapping> _columns = [];

    private LibraryTemplate() { } // EF

    public string Name { get; private set; } = null!;
    public ImportTemplateKind Kind { get; private set; }
    public Guid? InsurerId { get; private set; }
    public string? SheetName { get; private set; }
    public int HeaderRow { get; private set; }
    public IReadOnlyList<ColumnMapping> Columns => _columns;
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<LibraryTemplate> Create(
        string name, ImportTemplateKind kind, Guid? insurerId, string? sheetName, int headerRow, IEnumerable<ColumnMapping> columns, string? notes)
    {
        var template = new LibraryTemplate { Kind = kind };
        var result = template.Update(name, insurerId, sheetName, headerRow, columns, notes);
        return result.IsFailure ? result.Error : template;
    }

    public Result Update(string name, Guid? insurerId, string? sheetName, int headerRow, IEnumerable<ColumnMapping> columns, string? notes)
    {
        // Valida com as mesmas regras do modelo da corretora.
        var check = ImportTemplate.Create(name, Kind, insurerId, sheetName, headerRow, columns, false, notes);
        if (check.IsFailure)
        {
            return check.Error;
        }

        var t = check.Value;
        Name = t.Name;
        InsurerId = t.InsurerId;
        SheetName = t.SheetName;
        HeaderRow = t.HeaderRow;
        Notes = t.AiNotes;
        _columns.Clear();
        _columns.AddRange(t.Columns);
        Touch();
        return Result.Success();
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Touch();
    }

    /// <summary>Modelo pronto para importar (nao salvo) ou para virar copia da corretora.</summary>
    public ImportTemplate ToTemplate(string? name = null) =>
        ImportTemplate.Create(name ?? Name, Kind, InsurerId, SheetName, HeaderRow, Columns, false, Notes).Value;
}
