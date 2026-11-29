using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise exact printed BOM review identities using invented stored transcripts and the existing audit command.</summary>
internal static class PrintedBomReviewChecks
{
    private const string Title = "BILL OF MATERIALS";
    private const string Section = "BOM Details";
    private const string Header = "| Item | Description | Qty | UoM | Supplier |";
    private const string Ruler = "| --- | --- | --- | --- | --- |";
    private const string First = "| TEST-T850 | Locator rod | 2.75 | kg | Practice Foundry |";
    private const string SameCode = "| TEST-T850 | Return rod | 1 | ea | Practice Foundry |";
    private const string Clipped = "| TEST-MISS-31 | Broken rod | 2 | | Practice Foundry |";
    private const string Ambiguous = "| TEST-AMB-45 | Blanks | 1,234 | kg | Practice Foundry |";

    /// <summary>Check existing assertion identities, exact independent duplicates, archive-safe review, and exclusions.</summary>
    internal static async Task RunAsync()
    {
        var id = Guid.NewGuid();
        var reading = new Reading(id) { Json = Publication(id, Title, "Other details") };
        var store = new Store();
        var sources = new ReviewSources(new ExtractEvidenceCandidates(reading));
        var reviews = new CandidateReviewQueries(sources, store);
        var baseline = (await reviews.ListAsync(id, 0, 50, default)).Value!;
        reading.Json = Publication(id);
        var snapshot = DocumentObservationParser.Project(id, reading.Json, default);
        var scoped = (await reviews.ListAsync(id, 0, 50, default)).Value!;
        Check.Require(baseline.Items.Count == 1 && scoped.Items.Count == 3 &&
            scoped.Items[0].AssertionId == baseline.Items[0].AssertionId,
            "Add new printed targets after prior assertions without reminting existing IDs.");
        var rows = scoped.Items.Skip(1).ToArray();
        Check.Require(rows[0].AssertionId != rows[1].AssertionId &&
            rows.All(item => item.Source is { RawValue: "TEST-T850", NormalizedValue: "TEST-T850",
                Field: CandidateFields.PartId, Status: CandidateLexicon.Candidate, Evidence.Count: 2 } &&
                item.Source.Evidence[1].Excerpt == Header) &&
            rows[0].Source.RowContext == new CandidateRowContext(1, 1, 4, 6) &&
            rows[1].Source.RowContext == new CandidateRowContext(1, 1, 4, 7) &&
            rows[0].Source.Evidence[0].Excerpt == First && rows[1].Source.Evidence[0].Excerpt == SameCode,
            "Keep physical rows distinct, even with identical codes, and quote their unmodified heading/row.");

        var actor = Guid.NewGuid();
        var command = new SaveCandidateReview(sources, store);
        var at = new ReviewTarget(id, rows[0].AssertionId);
        var choice = new ReviewDecisionInput(Guid.NewGuid(), 0, "correct", "TEST-TB50", null, "Printed original checked.");
        var outcome = (await command.ExecuteAsync(at, actor, choice, default)).Value;
        Check.Require(outcome is { CorrectedValue: "TEST-TB50", Version: 1 } && outcome.ActorId == actor &&
            store.Saved?.Source.Assertion.RawValue == "TEST-T850" && store.Saved.Source.Assertion.Evidence[0].Excerpt == First &&
            JsonSerializer.Serialize(DocumentObservationParser.Project(id, reading.Json, default)) == JsonSerializer.Serialize(snapshot),
            "Only an explicit attributed review can persist an alternate code; the stored reading and observations stay original.");

        foreach (string alternative in new[] { Publication(id, "WORK INSTRUCTIONS"), Publication(id, extraColumn: true),
            Publication(id, secondPage: true) })
        {
            reading.Json = alternative;
            var result = (await reviews.ListAsync(id, 0, 50, default)).Value!;
            Check.Require(result.Items.Count == 1 && result.Items[0].AssertionId == baseline.Items[0].AssertionId,
                "Unscoped, ambiguously delimited or multi-page text must not add printed BOM assertions.");
        }
    }

    /// <summary>Create an invented saved OCR envelope with optional alternative title, section, columns or another page.</summary>
    private static string Publication(Guid id, string title = Title, string section = Section,
        bool extraColumn = false, bool secondPage = false)
    {
        string[] body = [Header, Ruler, First, SameCode, Clipped, Ambiguous];
        if (extraColumn) body = body.Select((line, index) => line + (index switch
        {
            0 => " Item |", 1 => " --- |", _ => " OTHER-77 |"
        })).ToArray();
        string[] lines = ["Part: BASE-11", title, section, .. body];
        var text = string.Join('\n', lines);
        return JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.SpurTablePrefix + "synthetic",
            fragments = Enumerable.Range(1, secondPage ? 2 : 1).Select(page => new
            {
                method = Wire.Ocr, locator = new { kind = Wire.Page, page }, text = page == 1 ? text : "Independent page"
            }),
            warnings = Array.Empty<string>()
        });
    }

    /// <summary>Expose the unchanged stored publication only through the existing receipt query.</summary>
    private sealed class Reading(Guid receipt) : IDocumentReads
    {
        internal required string Json { get; set; }

        /// <inheritdoc />
        public Task<DocumentResultView?> GetResultAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<DocumentResultView?>(receipt == id ? new(ReadingAvailability.Published, Json) : null);

        /// <inheritdoc />
        public Task<DocumentIndexStatusView?> GetIndexStatusAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<DocumentStatusView?> GetStatusAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>Observe review writes independently of the receipt projection or original source.</summary>
    private sealed class Store : ICandidateReviewReads, ICandidateReviewWriter
    {
        internal ReviewWrite? Saved { get; private set; }

        /// <inheritdoc />
        public Task<IReadOnlyDictionary<string, ReviewDecision>> GetLatestAsync(Guid id, IReadOnlyList<string> targets,
            CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<string, ReviewDecision>>(new Dictionary<string, ReviewDecision>());

        /// <inheritdoc />
        public Task<ReviewDetail?> GetSavedAsync(ReviewTarget target, int after, int limit, CancellationToken ct) =>
            Task.FromResult<ReviewDetail?>(null);

        /// <inheritdoc />
        public Task<ReviewReplay?> FindOperationAsync(ReviewTarget target, Guid operation, CancellationToken ct) =>
            Task.FromResult<ReviewReplay?>(null);

        /// <inheritdoc />
        public Task<ReviewResult<ReviewDecision>> AppendAsync(ReviewWrite write, CancellationToken ct)
        {
            Saved = write;
            return Task.FromResult(new ReviewResult<ReviewDecision>(new(write.ExpectedVersion + 1, write.OperationId, write.Action,
                write.CorrectedValue, write.CorrectedUnit, write.Reason, write.ActorId, DateTimeOffset.UnixEpoch)));
        }
    }
}
