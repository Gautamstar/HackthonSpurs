using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Describe one physically read label without interpreting nearby OCR or changing the observed publication.</summary>
public static class ObservedRowDetails
{
    /// <summary>Preserve row's fields, locator and issues and optionally disclose a lone recognized label from the OCR reader.</summary>
    public static ObservedRowDetail Project(ObservationRow row, string? readerVersion) =>
        new(row.RowKey, row.Kind, row.ScopeKey, row.Label, row.Locator, row.Fields, row.Issues, Unavailable(row, readerVersion));

    /// <summary>Require original raw text and its sole evidence at one exact positive OCR row or transcript coordinate.</summary>
    private static ObservedUnavailableValue? Unavailable(ObservationRow row, string? readerVersion)
    {
        if (!IsOcr(readerVersion) || row.Kind != ObservationWire.SourceRow || row.ScopeKey is not null ||
            !row.Issues.Contains(ObservationWire.Unattributed, StringComparer.Ordinal) || !HasLocation(row.Locator) ||
            row.Fields is not [{ Field: ObservationWire.SourceText, Status: ObservationWire.Observed,
                Literal: { } label, Normalized: null, Unit: null, Evidence: [var evidence] }] ||
            row.Label != label || label.Length is 0 or > Policy.MaxCandidateHeading || label.Any(char.IsControl) ||
            evidence.Locator != row.Locator || evidence.Excerpt != label || evidence.CellSource is not null)
            return null;
        return PublishedTextObservationFields.StandaloneLabel(label.Trim()) is { } field ? new(field, label) : null;
    }

    /// <summary>Restrict disclosure to tracked page OCR readers, not native or synthetic cells.</summary>
    private static bool IsOcr(string? version) => version == Wire.LocalPdfVersion ||
        version?.StartsWith(Wire.SpurPrefix, StringComparison.Ordinal) == true ||
        version?.StartsWith(Wire.SpurTablePrefix, StringComparison.Ordinal) == true;

    /// <summary>Reject ambiguous location spaces or a bare page without an exact positive band or line.</summary>
    private static bool HasLocation(ObservationLocator locator) =>
        locator is { Kind: Wire.Page, Page: > 0, Fragment: > 0, Sheet: null, Range: null, Column: null } &&
        locator is { Row: > 0, Line: null } or { Row: null, Line: > 0 };
}
