using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Versioned field assertions scoped to one opaque receipt, not accepted product facts.</summary>
public sealed record CandidateProjection(Guid DocumentId, int Version, IReadOnlyList<CandidateAssertion> Assertions)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExtensionOmitted { get; init; }

    internal IReadOnlyList<CandidateWorkbookRowContext> WorkbookRows { get; init; } = [];
    internal (int HeaderLine, IReadOnlySet<int> Ordinals)? OcrHeaderSupport { get; init; }

    /// <summary>Return the private native row proof for an assertion ordinal, if it came from a workbook block.</summary>
    internal CandidateWorkbookRowContext? WorkbookRowAt(int ordinal) =>
        ordinal >= 0 && ordinal < WorkbookRows.Count ? WorkbookRows[ordinal] : null;

    /// <summary>Allow a standalone metadata ordinal only for the first explicit OCR table on the first fragment.</summary>
    public bool IsDocumentHeaderAt(int ordinal, CandidateRowContext row) => row is { Page: 1, FragmentOrdinal: 1, Geometry: false } &&
        OcrHeaderSupport is { } support && row.HeaderLine == support.HeaderLine && support.Ordinals.Contains(ordinal);
}
