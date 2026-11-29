using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Versioned field assertions scoped to one opaque receipt, not accepted product facts.</summary>
public sealed record CandidateProjection(Guid DocumentId, int Version, IReadOnlyList<CandidateAssertion> Assertions)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExtensionOmitted { get; init; }

    /// <summary>Internal exact publication fingerprint, not used to mint or change legacy assertion identities.</summary>
    internal string? SourceFingerprint { get; init; }

    internal IReadOnlyList<CandidateWorkbookRowContext> WorkbookRows { get; init; } = [];
    internal IReadOnlyDictionary<int, CandidateOcrHeader> OcrHeaderSupport { get; init; } =
        new Dictionary<int, CandidateOcrHeader>();
    internal IReadOnlyDictionary<(int Page, int Fragment), int[]> OcrCertificateTypes { get; init; } =
        new Dictionary<(int Page, int Fragment), int[]>();

    /// <summary>Return the private native row proof for an assertion ordinal, if it came from a workbook block.</summary>
    internal CandidateWorkbookRowContext? WorkbookRowAt(int ordinal) =>
        ordinal >= 0 && ordinal < WorkbookRows.Count ? WorkbookRows[ordinal] : null;

    /// <summary>Allow a standalone OCR metadata assertion only for an independently scoped table row.</summary>
    public bool IsDocumentHeaderAt(int ordinal, CandidateRowContext row) =>
        OcrHeaderSupport.TryGetValue(ordinal, out var scope) && scope.Contains(row);

    /// <summary>Detect original standalone certificate types in this fragment that do not prove an association to this row.</summary>
    public bool HasUnboundCertificateFor(CandidateRowContext row) =>
        OcrCertificateTypes.TryGetValue((row.Page, row.FragmentOrdinal), out var ordinals) &&
        ordinals.Any(ordinal => !IsDocumentHeaderAt(ordinal, row));
}
