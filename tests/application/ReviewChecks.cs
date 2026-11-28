using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class ReviewChecks
{
    /// <summary>Exercise the review use cases over application-owned read and append ports.</summary>
    internal static async Task RunAsync()
    {
        var documentId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var reading = new Reading(documentId)
        {
            Publication = CandidateChecks.OcrResult(documentId,
                "Unit cost: 12.50 CAD\nOrigine : Inconnu\nHS: 7318.15; HS: 7326.90\nPart: A-17\nPart: A-17")
        };
        var sources = new ReviewSources(new ExtractEvidenceCandidates(reading));
        var store = new ReviewStore();
        var queries = new CandidateReviewQueries(sources, store);
        var command = new SaveCandidateReview(sources, store);
        var page = (await queries.ListAsync(documentId, 0, 50, default)).Value!;
        Check.Require(page.Items.Count == 6 && page.NextOffset is null && store.Appends == 0 &&
            page.Items.All(item => item.Version == 0 && item.LatestDecision is null), "Reads must not create draft reviews.");
        var part = page.Items.Where(item => item.Source.Field == "partId").ToArray();
        Check.Require(part.Length == 2 && part[0].AssertionId != part[1].AssertionId,
            "Identical text with an identical page citation may still occur twice.");
        var first = (await queries.ListAsync(documentId, 0, 1, default)).Value!;
        Check.Require(first.Items[0].AssertionId == page.Items[0].AssertionId && first.NextOffset == 1 &&
            (await queries.ListAsync(documentId, 0, 51, default)).Error == Errors.InvalidReviewRequest,
            "Page limits cannot affect source IDs and invalid limits must fail.");

        foreach (var item in page.Items.Where(item => item.Source.Status != "candidate"))
        {
            var badTarget = new ReviewTarget(documentId, item.AssertionId);
            var denied = await command.ExecuteAsync(badTarget, actorId, New("accept"), default);
            Check.Require(denied.Error == Errors.ReviewSourceUnresolved, "Unresolved and competing candidates cannot be accepted.");
            denied = await command.ExecuteAsync(badTarget, actorId, New("correct", "12.75", "CAD", "Source check."), default);
            Check.Require(denied.Error == Errors.ReviewSourceUnresolved, "A correction must not fabricate provenance.");
        }

        var cost = page.Items.Single(item => item.Source.Field == "unitCost");
        var target = new ReviewTarget(documentId, cost.AssertionId);
        foreach (var invalid in new[]
        {
            New("correct", "12.75", "CAD"), New("correct", "12.75", reason: "Evidence checked."),
            New("correct", "12,75", "CAD", "Evidence checked."), New("correct", "12.75", "unknown", "Evidence checked."),
            New("correct", "12.75", "CAD", "\0"), New("accept", "12.75"), New("approve")
        })
        {
            var outcome = await command.ExecuteAsync(target, actorId, invalid, default);
            Check.Require(outcome.Error == Errors.InvalidReviewRequest, "A malformed review must not reach the adapter.");
        }
        Check.Require(store.Appends == 0, "Failed validation must not append a decision.");

        var input = New("correct", "12.750", "cad", "Original checked.");
        var saved = (await command.ExecuteAsync(target, actorId, input, default)).Value!;
        Check.Require(saved is { Version: 1, CorrectedValue: "12.750", CorrectedUnit: "CAD" } &&
            saved.ActorId == actorId && store.Snapshot?.Assertion.RawValue == "12.50 CAD" &&
            store.Snapshot?.Assertion.Evidence.Single().Excerpt == "Unit cost: 12.50 CAD",
            "Persist caller identity and canonical correction alongside the untouched provenance.");
        reading.Publication = CandidateChecks.OcrResult(documentId, "Part: New-17");
        var archived = (await queries.DetailAsync(target, 0, 25, default)).Value!;
        Check.Require(archived.Source.RawValue == "12.50 CAD" && archived.History.SequenceEqual([saved]),
            "The saved original remains readable independently of later candidate projections.");
        Check.Require((await command.ExecuteAsync(target, actorId, input, default)).Value == saved && store.Appends == 1,
            "A lost response may be retried even if the assertion disappears from the current projection.");
        Check.Require((await command.ExecuteAsync(target, Guid.NewGuid(), input, default)).Error == Errors.ReviewOperationConflict,
            "Changing the authenticated actor cannot replay another review operation.");
        Check.Require((await command.ExecuteAsync(target, actorId, New("reject"), default)).Error == Errors.ReviewAssertionNotFound,
            "A superseded candidate identity cannot receive new decisions.");
    }

    /// <summary>Construct a version-zero decision with the supplied action and possible reviewer correction.</summary>
    private static ReviewDecisionInput New(string action, string? value = null, string? unit = null, string? reason = null) =>
        new(Guid.NewGuid(), 0, action, value, unit, reason);

    /// <summary>Return only the currently published test JSON for documentId.</summary>
    private sealed class Reading(Guid documentId) : IDocumentReads
    {
        internal required string Publication { get; set; }

        /// <inheritdoc />
        public Task<DocumentResultView?> GetResultAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<DocumentResultView?>(id == documentId ? new(ReadingAvailability.Published, Publication) : null);

        /// <inheritdoc />
        public Task<DocumentStatusView?> GetStatusAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<DocumentIndexStatusView?> GetIndexStatusAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>Record the command boundary in memory; the database guard is exercised by integration tests.</summary>
    private sealed class ReviewStore : ICandidateReviewReads, ICandidateReviewWriter
    {
        internal int Appends { get; private set; }
        internal ReviewSource? Snapshot { get; private set; }
        private ReviewReplay? replay;

        /// <inheritdoc />
        public Task<IReadOnlyDictionary<string, ReviewDecision>> GetLatestAsync(Guid documentId,
            IReadOnlyList<string> assertionIds, CancellationToken ct)
        {
            Dictionary<string, ReviewDecision> result = [];
            if (Snapshot is { } source && source.Target.DocumentId == documentId && assertionIds.Contains(source.Target.AssertionId))
                result.Add(source.Target.AssertionId, replay!.Decision);
            return Task.FromResult<IReadOnlyDictionary<string, ReviewDecision>>(result);
        }

        /// <inheritdoc />
        public Task<ReviewDetail?> GetSavedAsync(ReviewTarget target, int afterVersion, int limit, CancellationToken ct) =>
            Task.FromResult<ReviewDetail?>(Snapshot?.Target == target && replay is { } saved
                ? new(target.DocumentId, target.AssertionId, Snapshot.ProjectionVersion, Snapshot.Assertion,
                    saved.Decision.Version, saved.Decision, afterVersion < saved.Decision.Version ? [saved.Decision] : [], null)
                : null);

        /// <inheritdoc />
        public Task<ReviewReplay?> FindOperationAsync(ReviewTarget target, Guid operationId, CancellationToken ct) =>
            Task.FromResult(Snapshot?.Target == target && replay?.Decision.OperationId == operationId ? replay : null);

        /// <inheritdoc />
        public Task<ReviewResult<ReviewDecision>> AppendAsync(ReviewWrite write, CancellationToken ct)
        {
            Appends++;
            Snapshot = write.Source;
            var decision = new ReviewDecision(write.ExpectedVersion + 1, write.OperationId, write.Action, write.CorrectedValue,
                write.CorrectedUnit, write.Reason, write.ActorId, DateTimeOffset.UnixEpoch);
            replay = new(decision, write.Fingerprint);
            return Task.FromResult(new ReviewResult<ReviewDecision>(decision));
        }
    }
}
