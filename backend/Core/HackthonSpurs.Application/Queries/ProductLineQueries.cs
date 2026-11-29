using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Build current private product comparisons without modifying originals, reviews or decision history.</summary>
/// <param name="reads">Immutable product baselines, links and decisions.</param>
/// <param name="rows">Current receipt projections and reviewed source heads.</param>
/// <param name="clock">UTC time source to evaluate reviewed validity dates.</param>
public sealed class ProductLineQueries(IProductLineReads reads, ProductReviewRows rows, TimeProvider clock)
{
    /// <summary>Read one bounded page at offset with a caller-selected limit.</summary>
    public async Task<ReviewResult<IReadOnlyList<ProductLine>>> ListAsync(int offset, int limit, CancellationToken ct) =>
        offset < 0 || limit is < 1 or > Policy.MaxProductPage
            ? new(Error: Errors.InvalidProductRequest) : new(await reads.ListAsync(offset, limit, ct));

    /// <summary>Read a stable ascending audit page for field on id after the supplied version.</summary>
    public async Task<ReviewResult<IReadOnlyList<ProductRelianceDecision>>> HistoryAsync(Guid id, string field, int after,
        int limit, CancellationToken ct)
    {
        if (!ProductProofRules.Fields.Contains(field) || after < 0 || limit is < 1 or > Policy.MaxProductPage)
            return new(Error: Errors.InvalidProductRequest);
        if (await reads.GetAsync(id, ct) is null) return new(Error: Errors.ProductLineNotFound);
        return new(await reads.HistoryAsync(id, field, after, limit, ct));
    }

    /// <summary>Read one consistent baseline and all current comparisons for line id.</summary>
    public Task<ReviewResult<ProductLineDetail>> DetailAsync(Guid id, CancellationToken ct) =>
        reads.ReadSnapshotAsync(token => AssembleAsync(id, token), ct);

    /// <summary>Build detail within the caller's snapshot, optionally using the instant of a locked authorization.</summary>
    internal async Task<ReviewResult<ProductLineDetail>> AssembleAsync(Guid id, CancellationToken ct, DateTimeOffset? asOf = null)
    {
        var line = await reads.GetAsync(id, ct);
        if (line is null) return new(Error: Errors.ProductLineNotFound);
        var links = await reads.LinksAsync(id, ct);
        var history = await reads.DecisionsAsync(id, ct);
        var baselineRow = await CurrentRowAsync(line.Source, ct);
        var baselineActive = ProductScopeEvidence.Verify(line) && (line.Source is null || baselineRow is not null &&
            baselineRow.Location == line.Location && ProductProofRules.WorkbookIdentity(baselineRow) == line.Identity);
        var baseline = !baselineActive ? [] : baselineRow is not null ? BaselineValues(baselineRow) : line.Values;

        var uniquePart = links.Any(link => link.UniquePartHsOnly) && await reads.UniquePartAsync(line.Identity.PartId, ct);
        var today = DateOnly.FromDateTime((asOf ?? clock.GetUtcNow()).UtcDateTime);
        List<ProductLinkedRow> current = [];
        foreach (var link in links)
        {
            var row = await CurrentRowAsync(link.Source, ct);
            bool active = baselineActive && row is not null && row.Location == link.Location &&
                (link.ReviewedBlanketSupplier ? BlanketSupplierLink.Allows(line, baselineRow, row, link.Source, today, pinVersions: false)
                    : link.UniquePartHsOnly ? uniquePart && PartOnlyClassification.Allows(line.Identity, row, link.Source)
                    : ProductProofRules.Links(line.Identity, row));
            var metadata = row is null ? new(null, null, null, false) : ProductSourceQualifications.ForLink(row, link);
            current.Add(new(link with
            {
                Active = active, DocumentType = metadata.DocumentType, DocumentDate = metadata.DocumentDate,
                ValidFrom = metadata.ValidFrom, ValidTo = metadata.ValidTo
            }, row, metadata));
        }

        var comparisons = ProductProofRules.Fields.Select(field => ProductComparisons.Build(field, today, line.Identity,
            baselineActive, baseline, baselineRow, current, history)).ToArray();
        comparisons = ProductOriginIntegrity.Bind(line, comparisons, current);
        var authorizations = TrackerOriginAuthority.Read(line, baselineRow, current, comparisons, today);
        var disagreement = ProductDeclaredOriginPolicy.Conflict(line, baselineRow, current, comparisons, authorizations);
        comparisons = ProductDeclaredOriginPolicy.Bind(comparisons, disagreement);
        return new(new(line, baselineActive, current.Select(item => item.Link with
        {
            Certificate = ProductSourceQualifications.Certificate(item.Metadata, today, item.Link.Active)
        }).ToArray(), comparisons)
        {
            TrackerOriginAuthorizations = authorizations,
            DeclaredOriginConflict = disagreement
        });
    }

    /// <summary>Return unambiguous latest reviewed baseline values with the original assertion still visible.</summary>
    internal static IReadOnlyList<ProductValue> BaselineValues(ProductReviewedRow row) => row.Claims
        .Select(ProductProofRules.Value).OfType<ProductValue>().Where(item => ProductProofRules.IsValueField(item.Field))
        .GroupBy(item => item.Field, StringComparer.Ordinal)
        .Where(items => items.Select(item => (ProductProofRules.Comparable(item.Field, item.Value), item.Unit)).Distinct().Count() == 1)
        .Select(items => items.First()).ToArray();

    /// <summary>Read current reviews for an existing source, treating absent or unprojectable provenance as unavailable.</summary>
    private async Task<ProductReviewedRow?> CurrentRowAsync(ProductSourceRef? source, CancellationToken ct) =>
        source is not null ? (await rows.GetAsync(source, false, ct, includeFingerprint: true)).Value : null;
}
