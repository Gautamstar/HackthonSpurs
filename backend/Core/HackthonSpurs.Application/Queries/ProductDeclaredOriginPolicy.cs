using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Keep the printed BOM assertion visible as a disagreement, never as independent proof.</summary>
internal static class ProductDeclaredOriginPolicy
{
    /// <summary>Find a uniquely cited BOM country and a conflicting, otherwise qualified independent declaration.</summary>
    internal static ProductDeclaredOriginConflict? Conflict(ProductLine line, ProductReviewedRow? baseline,
        IReadOnlyList<ProductLinkedRow> links, IReadOnlyList<ProductComparison> comparisons,
        IReadOnlyList<TrackerOriginAuthorization> authority)
    {
        if (line.Basis != ProductWire.Workbook || line.Source is null || baseline is null ||
            baseline.Location is not { Sheet: { } sheet, Row: { } row }) return null;
        var candidates = baseline.Claims.Where(claim => claim.Source.Assertion.Field == CandidateFields.DeclaredOrigin)
            .Take(2).ToArray();
        if (candidates is not [var claim] || PrintedWorkbookCountry(claim.Source.Assertion, sheet, row) is not { } printed)
            return null;
        var declared = comparisons.Single(item => item.Field == CandidateFields.DeclaredOrigin);
        var reviewed = declared.Baseline is { } value && value.AssertionId == claim.Source.Target.AssertionId &&
            value.Version == claim.Head?.Version ? value : null;
        var effective = Country(reviewed?.Value);
        var eligible = authority.Where(item => item.Eligible).Select(Key).ToHashSet();
        var independent = declared.Sources.Where(item => item.DocumentId != line.Source.DocumentId &&
            item.EligibleForReliance && eligible.Contains((item.LinkId, item.AssertionId, item.Version))).ToArray();
        bool disagrees = independent.Any(item => Different(printed, Country(item.Value)) ||
            Different(effective, Country(item.Value)) || Different(printed, Country(item.Source.NormalizedValue)));
        if (!disagrees) return null;
        var compared = independent.Select(item => item.LinkId).ToHashSet();
        var publications = links.Where(item => compared.Contains(item.Link.Id)).OrderBy(item => item.Link.Id)
            .Select(item => new { item.Link.Id, item.Row?.SourceFingerprint }).ToArray();
        var fingerprint = baseline.SourceFingerprint is null || publications.Any(item => item.SourceFingerprint is null)
            ? null : ProductProofDigest.Of(new { line.Id, line.Scope, baseline.SourceFingerprint, publications });
        return new(claim.Source.Target.AssertionId, effective is null ? null : reviewed!.Version, fingerprint);
    }

    /// <summary>Bind only the conflicting declared comparison to exact publications; keep older events append-only.</summary>
    internal static ProductComparison[] Bind(ProductComparison[] comparisons, ProductDeclaredOriginConflict? conflict) =>
        conflict is null ? comparisons : comparisons.Select(item => BindComparison(item, conflict)).ToArray();

    /// <summary>Block source choices without the required BOM review or generation pins and requalify only exact saved reliance.</summary>
    private static ProductComparison BindComparison(ProductComparison item, ProductDeclaredOriginConflict conflict)
    {
        if (!ProductOriginIntegrity.IsOrigin(item.Field)) return item;
        if (item.Field == CandidateFields.DeclaredOrigin)
        {
            var revision = ProductProofDigest.Of(new { comparison = item.Revision, exactDeclaredOrigin = conflict.BasisFingerprint });
            var latest = item.History.LastOrDefault();
            item = item with { Revision = revision, Decision = latest?.Revision == revision ? latest : null };
        }
        string? restriction = conflict.ReviewedVersion is null ? TrackerWire.OriginBomReviewRequired :
            conflict.BasisFingerprint is null ? TrackerWire.OriginConflict : null;
        return restriction is null ? item : item with
        {
            Decision = item.Decision?.Action == ProductWire.RelyOnSource ? null : item.Decision,
            Sources = item.Sources.Select(source => source.EligibleForReliance
                ? source with { EligibleForReliance = false, Restriction = restriction } : source).ToArray()
        };
    }

    /// <summary>Prove that the separately saved decision considered this exact BOM head and the selected linked source version.</summary>
    internal static bool Resolves(ProductDeclaredOriginConflict conflict, ProductComparison comparison,
        IReadOnlyList<ProductComparisonSource> qualified)
    {
        if (conflict.BasisFingerprint is null || conflict.ReviewedVersion is not { } version ||
            comparison.Decision is not { Action: ProductWire.RelyOnSource, ComparedBaseline: { } bom } decision ||
            bom.AssertionId != conflict.AssertionId || bom.Version != version) return false;
        return qualified.Where(source => source.AssertionId == decision.AssertionId &&
            (decision.SelectedLinkId is null || decision.SelectedLinkId == source.LinkId)).Take(2).ToArray() is [var chosen] &&
            decision.ComparedSources.Any(item => item.EligibleForReliance && item.LinkId == chosen.LinkId &&
                item.DocumentId == chosen.DocumentId && item.AssertionId == chosen.AssertionId && item.Version == chosen.Version);
    }

    /// <summary>Use only the actual placed workbook value, not a header, neighboring row or evaluated/cached formula.</summary>
    private static string? PrintedWorkbookCountry(CandidateAssertion assertion, string sheet, int row) =>
        assertion.Status == CandidateLexicon.Candidate &&
        assertion.Evidence.Count(item => item.CellSource == WorkbookFormat.Literal && item.Locator.Kind == Wire.Cells &&
            item.Locator.Sheet == sheet && WorkbookPublishedCells.Coordinates(item.Locator.Range)?.Row == row &&
            item.Excerpt == assertion.RawValue) == 1 ? Country(assertion.NormalizedValue) : null;

    /// <summary>Accept extractor- or review-normalized codes only, never inventing a country from unresolved text.</summary>
    private static string? Country(string? value) => value is { Length: 2 } && value.All(char.IsAsciiLetterUpper) ? value : null;

    /// <summary>Require both values to be known before alleging disagreement.</summary>
    private static bool Different(string? left, string? right) => left is not null && right is not null && left != right;

    /// <summary>Identify one exact documentary version within its particular recorded link.</summary>
    private static (Guid Link, string Assertion, int Version) Key(TrackerOriginAuthorization item) =>
        (item.LinkId, item.AssertionId, item.Version);
}
