using System.Text;
using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Publish literal UTF-8 CSV values and explicit blank positions without formula interpretation.</summary>
internal static class NativeCsvReader
{
    /// <summary>Parse identified CSV bytes with independent structural and output budgets.</summary>
    /// <param name="id">Receipt owning this result.</param>
    /// <param name="bytes">Immutable verified CSV original.</param>
    /// <param name="ct">Reader deadline or worker shutdown signal.</param>
    internal static ReadOutcome Read(Guid id, byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length > Policy.MaxDocumentBytes) return new(Error: Errors.CsvOverBudget.Code);
        using var source = new MemoryStream(bytes, writable: false);
        var result = new CsvResult(id);
        try
        {
            return CsvSyntax.Read(source, explicitCsv: true, ct, result.Append, result.Complete)
                ? new(Json: result.Serialize()) : new(Error: Errors.CsvUnreadable.Code);
        }
        catch (CsvBudgetException) { return new(Error: Errors.CsvOverBudget.Code); }
    }

    private sealed class CsvBudgetException : Exception;

    /// <summary>Accumulate only bounded fragments and coordinate-only blanks.</summary>
    /// <param name="id">Receipt owning all positions.</param>
    private sealed class CsvResult(Guid id)
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private readonly StringBuilder current = new();
        private readonly List<Fragment> fragments = [];
        private readonly List<Cell> blankCells = [];
        private int characters, rowCount;

        /// <summary>Retain the next literal character c or stop when the cell or total text budget is exhausted.</summary>
        internal void Append(char c)
        {
            if (current.Length >= Policy.MaxCsvCellText || ++characters > Policy.MaxCsvText)
                throw new CsvBudgetException();
            current.Append(c);
        }

        /// <summary>Record a complete field, including a zero-length value, at one-based row and column.</summary>
        internal void Complete(int row, int column)
        {
            if (fragments.Count + blankCells.Count >= Policy.MaxCsvCells) throw new CsvBudgetException();
            rowCount = row;
            var position = new Cell(Wire.CsvCell, row, column);
            if (current.Length == 0)
                blankCells.Add(position);
            else
            {
                fragments.Add(new(Wire.Native, position, current.ToString()));
                current.Clear();
            }
        }

        /// <summary>Serialize the versioned native result with an explicit warning when only blanks were read.</summary>
        internal string Serialize()
        {
            Warning[] warnings = fragments.Count == 0
                ? [new(Errors.CsvNoValues.Code, Errors.CsvNoValues.Message, blankCells[0])]
                : [];
            return JsonSerializer.Serialize(new
            {
                documentId = id,
                version = Wire.Version,
                readerVersion = Wire.CsvVersion,
                fragments,
                warnings,
                csv = new { rowCount, blankCells }
            }, Json);
        }

        private sealed record Cell(string Kind, int Row, int Column);
        private sealed record Fragment(string Method, Cell Locator, string Text);
        private sealed record Warning(string Code, string Message, Cell Locator);
    }
}
