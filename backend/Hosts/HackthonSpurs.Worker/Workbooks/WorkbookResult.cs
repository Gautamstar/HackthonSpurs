using System.Text.Json;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Accumulate one bounded, versioned result while retaining the legacy nonempty-fragment contract.</summary>
/// <param name="id">Receipt associated with all worksheet evidence.</param>
internal sealed class WorkbookResult(Guid id)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly List<Sheet> sheets = [];
    private readonly List<Fragment> fragments = [];
    private readonly List<Warning> warnings = [];
    private int explicitCells, textCharacters, sheetStart;

    /// <summary>Register one original worksheet in tab order, with a located notice for skipped visibility.</summary>
    internal void StartSheet(string name, string visibility)
    {
        sheets.Add(new(name, visibility, []));
        sheetStart = fragments.Count;
        if (visibility != WorkbookFormat.Visible)
            warnings.Add(new(Errors.WorkbookSheetSkipped.Code, Errors.WorkbookSheetSkipped.Message, new(Wire.Sheet, name)));
    }

    /// <summary>Record a sheet-level warning when the visible worksheet has no nonempty values.</summary>
    internal void CompleteSheet()
    {
        if (fragments.Count == sheetStart)
            warnings.Add(new(Errors.WorkbookNoValues.Code, Errors.WorkbookNoValues.Message, new(Wire.Sheet, sheets[^1].Name)));
    }

    /// <summary>Count an explicit visible cell before retaining its address or value.</summary>
    internal void CountCell()
    {
        if (++explicitCells > Policy.MaxWorkbookCells) throw new WorkbookReadFailure(budget: true);
    }

    /// <summary>Record the exact address and absence state of an explicit cell without inventing text.</summary>
    internal void AddNonValue(string address, string state) => sheets[^1].NonValueCells.Add(new(address, state));

    /// <summary>Add a stored value, its exact A1 address, native kind and provenance from literal or cache.</summary>
    internal void AddValue(string address, string text, string kind, string source)
    {
        textCharacters += text.Length;
        if (textCharacters > Policy.MaxWorkbookText) throw new WorkbookReadFailure(budget: true);
        fragments.Add(new(Wire.Native, new(Wire.Cells, sheets[^1].Name, address), text, new(kind, source)));
    }

    /// <summary>Serialize a complete workbook with legacy fragments/warnings and additive cell metadata.</summary>
    internal string Serialize() => JsonSerializer.Serialize(new
    {
        documentId = id,
        version = Wire.Version,
        readerVersion = Wire.WorkbookVersion,
        fragments,
        warnings,
        workbook = new { sheets }
    }, Json);

    private sealed record Sheet(string Name, string Visibility, List<NonValue> NonValueCells);
    private sealed record NonValue(string Address, string State);
    private sealed record CellLocation(string Kind, string Sheet, string Range);
    private sealed record SheetLocation(string Kind, string Sheet);
    private sealed record ValueMetadata(string Kind, string Source);
    private sealed record Fragment(string Method, CellLocation Locator, string Text, ValueMetadata Cell);
    private sealed record Warning(string Code, string Message, SheetLocation Locator);
}
