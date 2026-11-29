using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Track one explicit OCR table scope in a single exact page transcript.</summary>
/// <param name="locator">Original page citation shared by the literal transcript lines.</param>
/// <param name="fragmentOrdinal">One-based fragment ordinal, distinct from the original page number.</param>
internal sealed class OcrTableCandidates(CandidateLocator locator, int fragmentOrdinal)
{
    private static readonly Regex NonRecord = CandidateLabels.Whole(CandidateLexicon.OcrTableNonRecord);
    private string?[] headings = [];
    private string header = string.Empty;
    private int headerLine;
    private char delimiter;

    internal int HeaderLine => headerLine;

    /// <summary>Consume a bounded delimited heading or an aligned, identity-bearing row within the current table.</summary>
    internal bool ReadLine(string line, int lineNumber, out List<CandidateAssertion> assertions)
    {
        assertions = [];
        if (!TrySplit(line, out char separator, out var columns)) return EndTable();
        var fields = columns.Select(Heading).ToArray();
        if (fields.Any(IsAnchor) && fields.OfType<string>().Where(IsTableField).Distinct().Take(2).Count() == 2)
        {
            (headings, header, headerLine, delimiter) = (fields, line, lineNumber, separator);
            return true;
        }
        if (headings.Length == 0 || delimiter != separator || headings.Length != columns.Length) return EndTable();
        if (lineNumber == headerLine + 1 && separator == '|' && columns.All(IsTableRule)) return true;
        if (columns.Any(IsNonRecord)) return EndTable();

        var row = new CandidateRowContext(locator.Page!.Value, fragmentOrdinal, headerLine, lineNumber);
        CandidateEvidence[] evidence = [new(locator, line), new(locator, header)];
        for (int index = 0; index < headings.Length; index++)
        {
            if (headings[index] is not { } field || !IsTableField(field) || columns[index].Length == 0) continue;
            assertions.Add(CandidateValues.Create(field, columns[index], evidence) with { RowContext = row });
        }
        if (!assertions.Any(assertion => IsAnchor(assertion.Field) && assertion.NormalizedValue is not null))
        {
            assertions.Clear();
            return EndTable();
        }
        CandidateConflicts.Mark(assertions);
        return true;
    }

    /// <summary>End the active header at the first non-row, never carrying it past unrelated lines or a page boundary.</summary>
    private bool EndTable()
    {
        headings = [];
        return false;
    }

    /// <summary>Split exact pipe or tab columns without repairing missing fields, mixed delimiters or overflow.</summary>
    private static bool TrySplit(string line, out char separator, out string[] columns)
    {
        separator = default;
        columns = [];
        if (line.Length is 0 or > Policy.MaxOcrCandidateTableLine) return false;
        bool pipe = line.Contains('|');
        bool tab = line.Contains('\t');
        if (pipe == tab) return false;
        separator = pipe ? '|' : '\t';
        var content = pipe ? line.Trim() : line;
        if (pipe && content.Length >= 2 && content[0] == '|' && content[^1] == '|') content = content[1..^1];
        columns = content.Split(separator, Policy.MaxOcrCandidateTableColumns + 1).Select(column => column.Trim()).ToArray();
        return columns.Length is >= 2 and <= Policy.MaxOcrCandidateTableColumns &&
            columns.All(column => column.Length <= Policy.MaxCandidateValue && !column.Any(char.IsControl));
    }

    /// <summary>Recognize markdown-style table rules only as optional separators directly after a heading.</summary>
    private static bool IsTableRule(string text) => text.Trim(':') is { Length: >= 3 } rule && rule.All(character => character == '-');

    /// <summary>Map a short, complete heading without interpreting free text or converting units in OCR rows.</summary>
    internal static string? Heading(string column) => column.Length is > 0 and <= Policy.MaxCandidateHeading
        ? CandidateMetadata.Field(column) ?? CandidateLabels.Field(column) : null;

    /// <summary>Require the row to contain an independent product or part anchor rather than mere values or a supplier address.</summary>
    internal static bool IsAnchor(string? field) => field is CandidateFields.PartId or CandidateFields.ProductId;

    /// <summary>Restrict OCR table projection to literal identity, origin, HS and explicitly labelled metadata.</summary>
    internal static bool IsTableField(string field) => IsAnchor(field) || CandidateMetadata.IsMetadata(field) || field is
        CandidateFields.LineId or CandidateFields.LotId or CandidateFields.SupplierId or CandidateFields.SuggestedHs or
        CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin;

    /// <summary>Detect an explicit non-record or total formatted as a complete table cell.</summary>
    internal static bool IsNonRecord(string value) => CandidateValues.IsSummary(value) || NonRecord.IsMatch(value);
}
