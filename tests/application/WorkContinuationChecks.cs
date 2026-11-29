using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise exact target validation, safe read shapes and typed command input without external dependencies.</summary>
internal static class WorkContinuationChecks
{
    /// <summary>Check source validation and the caller-owned read/command behavior using only invented inputs.</summary>
    internal static async Task RunAsync()
    {
        var evidence = new Evidence(Guid.NewGuid());
        var publications = new ProductProofPublications();
        publications.Publications.Add(evidence.Receipt, ProductProofPublications.Workbook(evidence.Receipt));
        var reviewSources = new ReviewSources(new ExtractEvidenceCandidates(publications));
        var targets = new WorkContinuationTargetResolver(evidence, evidence, reviewSources, publications);
        var part = (await new CandidateReviewQueries(reviewSources, publications).ListAsync(evidence.Receipt, 0, 20, default))
            .Value!.Items.Single(item => item.Source.Field == CandidateFields.PartId);
        await CheckTargetsAsync(targets, evidence, part.AssertionId, publications);
        await CheckAccountBoundaryAsync(targets, evidence);
    }

    /// <summary>Bind row, issue and review version to the exact fixture rather than neighbors or a newer decision.</summary>
    private static async Task CheckTargetsAsync(WorkContinuationTargetResolver targets, Evidence evidence, string assertion,
        ProductProofPublications publications)
    {
        var row = new WorkContinuationTarget(WorkContinuationWire.Row, evidence.Receipt, ObservationQueue.Version, "BOM/2");
        Check.Require(await targets.ResolveAsync(row, default) == evidence.Fingerprint &&
            await targets.ResolveAsync(row with { ProjectionVersion = ObservationQueue.Version + 1 }, default) is null,
            "A work address pins one current generation, never the same row key in a newer generation.");
        var exception = row with { Kind = WorkContinuationWire.Exception, IssueCode = ObservationWire.MissingFields };
        Check.Require(await targets.ResolveAsync(exception, default) == evidence.Fingerprint &&
            await targets.ResolveAsync(exception with { RowKey = "BOM/3" }, default) is null,
            "A nearby real row without that issue cannot replace the selected exception.");
        var review = row with { Kind = WorkContinuationWire.Review, AssertionId = assertion, AssertionVersion = 0 };
        Check.Require(await targets.ResolveAsync(review, default) == evidence.Fingerprint &&
            await targets.ResolveAsync(review with { RowKey = "BOM/3" }, default) is null,
            "Review must address a pending assertion with a physical citation on this row, not its sibling.");
        publications.Review(evidence.Receipt, assertion, ReviewLexicon.Unresolved);
        Check.Require(await targets.ResolveAsync(review, default) is null &&
            await targets.ResolveAsync(review with { AssertionVersion = 1 }, default) == evidence.Fingerprint,
            "A new version needs explicit selection even when its decision remains unresolved.");
        publications.Review(evidence.Receipt, assertion, ReviewLexicon.Accept);
        Check.Require(await targets.ResolveAsync(review with { AssertionVersion = 2 }, default) is null,
            "A settled assertion cannot become resumable by guessing its new decision version.");
    }

    /// <summary>Never read another account or return an invalidated target; reject missing clear intent and bind request digests.</summary>
    private static async Task CheckAccountBoundaryAsync(WorkContinuationTargetResolver targets, Evidence evidence)
    {
        var owner = new UserView(Guid.NewGuid(), "qa", "Invented owner", Wire.AdminRole, true);
        var row = new WorkContinuationTarget(WorkContinuationWire.Row, evidence.Receipt, ObservationQueue.Version, "BOM/2");
        var store = new WorkStore(owner.Id);
        var read = new ReadWorkContinuation(store, targets);
        var save = new SaveWorkContinuation(store, targets);
        Check.Require((await read.ExecuteAsync(owner, default)) is { Version: 0, State: WorkContinuationWire.Empty, Target: null },
            "A new account must not inherit another account's last work.");
        store.Head = new(1, row, evidence.Fingerprint);
        Check.Require((await read.ExecuteAsync(owner, default)).Target == row &&
            (await read.ExecuteAsync(owner with { Role = Wire.ReaderRole }, default)) is
                { Version: 0, State: WorkContinuationWire.ReadOnly, Target: null } &&
            store.ReadCount == 2, "A reader cannot even load the account's previously administered work pointer.");
        evidence.Fingerprint = new string('b', 64);
        Check.Require((await read.ExecuteAsync(owner, default)) is
            { Version: 1, State: WorkContinuationWire.Unavailable, Target: null },
            "Do not return stale private coordinates even when the row key matches.");
        var change = new WorkContinuationChange(Guid.NewGuid(), 1, row);
        Check.Require((await save.ExecuteAsync(owner.Id, null, change, default)).Error == Errors.AuthenticationRequired,
            "Do not dispatch a write without the authenticated session lookup.");
        var first = (await save.ExecuteAsync(owner.Id, "synthetic-test-digest", change, default)).Value;
        var hash = store.Hash;
        await save.ExecuteAsync(owner.Id, "synthetic-test-digest", change, default);
        Check.Require(first is { Version: 2 } && hash == store.Hash && store.Source == evidence.Fingerprint,
            "The same command binds one stable fingerprint and the server-resolved source pin.");
        await save.ExecuteAsync(owner.Id, "synthetic-test-digest", change with { Target = null }, default);
        Check.Require(hash != store.Hash && store.Source is null, "Clear is a different exact operation, not the previous target.");
        Check.Require((await save.ExecuteAsync(owner.Id, "synthetic-test-digest", change with
            { Target = row with { Kind = "https://not-a-route.invalid" } }, default)).Error == Errors.InvalidWorkContinuationRequest,
            "Arbitrary navigation destinations are not typed work pointers.");

        try
        {
            JsonSerializer.Deserialize<WorkContinuationChange>(
                "{\"operationId\":\"10000000-0000-4000-8000-000000000001\",\"expectedVersion\":1}",
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Check.Require(false, "Omission of target must never be interpreted as a clear.");
        }
        catch (JsonException) { }
    }

    /// <summary>Supply exact partial-row observations with one known issue and a separate real sibling.</summary>
    private sealed class Evidence(Guid receipt) : IApplicabilityReads, IDocumentObservationReads
    {
        internal Guid Receipt { get; } = receipt;
        internal string Fingerprint { get; set; } = new string('a', 64);

        /// <inheritdoc />
        public Task<ApplicabilityRow?> RowAsync(Guid receiptId, string rowKey, CancellationToken ct)
        {
            if (receiptId != Receipt || rowKey is not ("BOM/2" or "BOM/3")) return Task.FromResult<ApplicabilityRow?>(null);
            var locator = rowKey == "BOM/2" ? new ObservationLocator(Wire.Cells, Sheet: "BOM", Range: "C2", Row: 2) :
                new ObservationLocator(Wire.Cells, Sheet: "BOM", Range: "C3", Row: 3);
            return Task.FromResult<ApplicabilityRow?>(new(new(Receipt, ObservationQueue.Version, Fingerprint, rowKey,
                ObservationWire.Material, locator, null), "BOM",
                [new(CandidateFields.PartId, "PART-1", "PART-1", null, CandidateLexicon.Candidate, [new(locator, "PART-1")])]));
        }

        /// <inheritdoc />
        public async Task<DocumentObservationPage?> ReadAsync(Guid id, int after, int limit, string? rowKey, CancellationToken ct, string? fingerprint = null)
        {
            if (rowKey is null || await RowAsync(id, rowKey, ct) is not { } source) return null;
            var row = new ObservationRow(rowKey, source.Reference.Kind, source.ScopeKey, null, source.Reference.Locator,
                source.Fields, rowKey == "BOM/2" ? [ObservationWire.MissingFields] : []);
            return new(Receipt, "Completed", ObservationWire.Partial, null, Media.Workbook, false, DateTimeOffset.UnixEpoch,
                ObservationQueue.Version, Fingerprint, Wire.WorkbookVersion, [], 1, 1, 1, [row], null);
        }

        /// <inheritdoc />
        public Task<bool> ReadyAsync(Guid receiptId, CancellationToken ct) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<ApplicabilityWindow> WindowAsync(ApplicabilityIdentity keys, ApplicabilityReference source, string? targetKind,
            Guid? baselineId, bool reverse, int limit, CancellationToken ct) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<ApplicabilityRow>> PhysicalAsync(Guid receiptId, ProductSourceLocation location, int limit,
            CancellationToken ct) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<CandidateAssertion>> SavedAssertionsAsync(ProductSourceRef reference, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    /// <summary>Capture command delegation and own-account read behavior, not PostgreSQL locking or replay.</summary>
    private sealed class WorkStore(Guid owner) : IWorkContinuationReads, IWorkContinuationWriter
    {
        internal WorkContinuationHead? Head { get; set; }
        internal string? Hash { get; private set; }
        internal string? Source { get; private set; }
        internal int ReadCount { get; private set; }

        /// <inheritdoc />
        public Task<WorkContinuationHead?> FindAsync(Guid accountId, CancellationToken ct)
        {
            ReadCount++;
            Check.Require(accountId == owner, "Read must use the server actor.");
            return Task.FromResult(Head);
        }

        /// <inheritdoc />
        public Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct) => read(ct);

        /// <inheritdoc />
        public async Task<ReviewResult<WorkContinuationReceipt>> ApplyAsync(Guid accountId, string sessionDigest,
            WorkContinuationChange change, string fingerprint, Func<WorkContinuationTarget, CancellationToken, Task<string?>> resolve,
            CancellationToken ct)
        {
            Check.Require(accountId == owner && sessionDigest == "synthetic-test-digest", "Write must carry server authentication.");
            Hash = fingerprint;
            Source = change.Target is { } target ? await resolve(target, ct) : null;
            return new(new(change.ExpectedVersion + 1));
        }
    }
}
