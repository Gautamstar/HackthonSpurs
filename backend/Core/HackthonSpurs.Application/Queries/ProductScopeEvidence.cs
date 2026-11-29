using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Verify the immutable physical scope of a line before reusing any reviewed proof.</summary>
internal static class ProductScopeEvidence
{
    /// <summary>Check a scoped line's current stored pin and locate it on its own immutable baseline row.</summary>
    internal static bool Verify(ProductLine line) => line.Scope is not { } scope ||
        scope.Current && scope.ProjectionVersion == ObservationQueue.Version && line.Basis == ProductWire.Workbook &&
        scope.BomReceiptId == line.Source?.DocumentId && scope.ProductKey == line.Identity.ProductId &&
        WorkbookRow(scope.Locator, line.Location) && scope.ScopeKey == line.Location!.Sheet;

    /// <summary>Reject a scoped line outside the supplied tracker receipt, product and printed revision.</summary>
    internal static bool Matches(ProductLine line, TrackerSelection selection) => Verify(line) &&
        (line.Scope is not { } scope || scope.BomReceiptId == selection.BomReceiptId &&
            scope.ProductKey == selection.ProductKey && scope.Revision == selection.Revision);

    /// <summary>Compare a directory-selected exact row with the same recorded scope pin, never with a parsed row-key suffix.</summary>
    internal static bool Matches(ProductLine line, ApplicabilityReference reference, ApplicabilityTrackerScope finalScope) =>
        Matches(line, new(finalScope.ProductKey, finalScope.Revision, finalScope.BomReceiptId, null)) &&
        WorkbookRow(reference.Locator, line.Location) &&
        (line.Scope is not { } scope || scope.RowKey == reference.RowKey &&
            scope.ProjectionVersion == reference.ProjectionVersion && scope.SourceFingerprint == reference.SourceFingerprint);

    /// <summary>Relate two workbook references only by trusted source sheet and physical record coordinates.</summary>
    private static bool WorkbookRow(ObservationLocator? locator, ProductSourceLocation? physical) =>
        locator is { Kind: Wire.Cells, Sheet: not null, Row: not null } &&
        physical is { Sheet: not null, Row: not null, HeaderRow: not null, FirstColumn: not null } &&
        locator.Sheet == physical.Sheet && locator.Row == physical.Row;
}
