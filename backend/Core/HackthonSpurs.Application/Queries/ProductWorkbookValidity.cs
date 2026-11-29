using System.Globalization;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Use a workbook's exact printed documentary start as a veto, never as approved metadata.</summary>
internal static class ProductWorkbookValidity
{
    /// <summary>Read one unambiguous literal start and reject inconsistent original or reviewed validity bounds.</summary>
    internal static (DateOnly? Start, bool Conflict, string? ReviewRestriction) Read(ProductReviewedRow row, string? type,
        string? approvedStart, string? approvedEnd)
    {
        if (row.Location is not { Sheet: { } sheet, Row: { } physical } ||
            !IsDocumentary(row, type)) return default;
        var starts = Starts(row).Take(2).ToArray();
        if (starts.Length == 0) return default;
        if (starts is not [var observed] || !LocatedLiteral(observed.Source.Assertion, sheet, physical) ||
            !Date(observed.Source.Assertion.NormalizedValue, out var from)) return (null, true, null);
        bool reviewedStart = Date(approvedStart, out var acceptedFrom);
        var printedEnds = row.Claims.Where(item => item.Source.Assertion.Field == CandidateFields.ValidTo)
            .Where(item => LocatedLiteral(item.Source.Assertion, sheet, physical));
        bool inconsistent = printedEnds.Any(item => Date(item.Source.Assertion.NormalizedValue, out var until) &&
            (from > until || reviewedStart && acceptedFrom > until)) ||
            Date(approvedEnd, out var end) && (from > end || reviewedStart && acceptedFrom > end);
        string? reviewRestriction = observed.Head is not null && !reviewedStart ? ProductWire.OriginValidityUnconfirmed : null;
        return (from, inconsistent, reviewRestriction);
    }

    /// <summary>Prevent activation by the calendar or by a later start review that this saved link never pinned.</summary>
    internal static string? LinkRestriction(ProductSourceMetadata metadata, ProductLink link, ProductReviewedRow row)
    {
        if (metadata.ObservedWorkbookStart is not { } observed) return null;
        var created = DateOnly.FromDateTime(link.CreatedAt.UtcDateTime);
        if (observed > created || Date(metadata.ValidFrom, out var approved) && approved > created)
            return ProductWire.SourceNotCurrent;
        return Starts(row).Any(claim => claim.Head is { } head && ProductProofRules.Approved(head) &&
            !link.Source.Assertions.Contains(new(claim.Source.Target.AssertionId, head.Version)))
            ? ApplicabilityWire.SourceVersionChanged : null;
    }

    /// <summary>Require any current workbook-start approval used by a new scoped link to be among its exact selected row claims.</summary>
    internal static bool IncludesReviewedStart(ProductReviewedRow full, ProductReviewedRow selected)
    {
        if (full.Location.Sheet is null || !IsDocumentary(full, null)) return true;
        return Starts(full).All(claim => claim.Head is not { } head ||
            ProductProofRules.Approved(head) && Starts(selected).Any(item =>
                item.Source.Target == claim.Source.Target && item.Head?.Version == head.Version));
    }

    /// <summary>Restrict this rule to a physically attributed origin certificate or supplier declaration.</summary>
    private static bool IsDocumentary(ProductReviewedRow row, string? type) =>
        type is ProductWire.OriginCertificate or ProductWire.SupplierDeclaration ||
        row.Claims.Any(item => item.Source.Assertion.Field == CandidateFields.DocumentType &&
            (item.Source.Assertion.NormalizedValue is ProductWire.OriginCertificate or ProductWire.SupplierDeclaration ||
             ProductProofRules.Value(item)?.Value is ProductWire.OriginCertificate or ProductWire.SupplierDeclaration));

    /// <summary>Return starts from exactly the row's physically grouped candidates, never independent detached metadata.</summary>
    private static IEnumerable<ProductReviewedClaim> Starts(ProductReviewedRow row) =>
        row.Claims.Where(item => item.Source.Assertion.Field == CandidateFields.ValidFrom);

    /// <summary>Require a unique literal value at this workbook cell row, not a header or an unevaluated formula.</summary>
    private static bool LocatedLiteral(CandidateAssertion source, string sheet, int row) =>
        source.Status == CandidateLexicon.Candidate && source.Evidence.Count(item => item.CellSource == WorkbookFormat.Literal &&
            item.Locator.Kind == Wire.Cells && item.Locator.Sheet == sheet &&
            WorkbookPublishedCells.Coordinates(item.Locator.Range)?.Row == row && item.Excerpt == source.RawValue) == 1;

    /// <summary>Parse the controlled normalized date without guessing from numeric spreadsheet serials or filenames.</summary>
    private static bool Date(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, ProductWire.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
