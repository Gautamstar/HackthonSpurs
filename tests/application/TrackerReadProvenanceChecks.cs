using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Verify offline orchestration of a single observation batch, actual UTC date and optional pointer independence.</summary>
internal static class TrackerReadProvenanceChecks
{
    private const string Product = "TRACK-P";

    /// <summary>Build the real tracker on synthetic native evidence and a recording observation port.</summary>
    internal static async Task RunAsync()
    {
        var receipt = Guid.NewGuid();
        var ledger = new ProductProofTestLedger();
        var publications = new ProductProofPublications();
        publications.Publications[receipt] = TrackerOriginChecks.Bom(receipt, "A");
        var clock = new EvidenceClock();
        var row = new TrackerObservationPointer(receipt, ObservationQueue.Version, "stored/opaque/value", new string('b', 64));
        var port = new TrackerObservationFixture(batch =>
        {
            Check.Require(ledger.ReadingSnapshot &&
                (batch.DocumentId, batch.Sheet, batch.ProductKey, batch.Revision, batch.HeaderRow, batch.Block, batch.LineColumn,
                    batch.PartColumn) == (receipt, Product, Product, "A", 3, 1, 1, 2) &&
                batch.Rows is [{ Row: 4, FirstCellColumn: 1, LineId: "10", PartId: "PIN-X" }],
                "Observation lookup must happen in one existing snapshot with exact native anchors.");
            return [new(4, row, null)];
        });
        var projection = new NativeBomProjection(publications);
        var proof = new ProductLineQueries(ledger,
            new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(publications)), publications), clock);
        var selection = new TrackerSelection(Product, "A", receipt, null);
        var tracker = new PrivateValueTrackerQueries(projection, ledger, proof, clock, port);
        var view = (await tracker.ReadAsync(selection, default)).Value!;
        Check.Require(port.Calls == 1 && clock.Calls == 1 && view.AsOf == new DateOnly(2031, 1, 2) &&
            view.Lines is [{ Observation: var matched, ObservationIssue: null, OriginStatus: TrackerWire.Unknown }] && matched == row &&
            view is { TotalValue: 25m, EvidenceCoveragePercent: 0m, PriorityIndex: 0 },
            "Use the same actual UTC clock and exactly one batch; the observation does not supply authority.");
        var ambiguous = new TrackerObservationFixture(_ => [new(4, null, ValueTrackerWire.ObservationAmbiguous)]);
        var untouched = (await new PrivateValueTrackerQueries(projection, ledger, proof, clock, ambiguous)
            .ReadAsync(selection, default)).Value!;
        Check.Require(untouched.Lines is [{ Observation: null, ObservationIssue: ValueTrackerWire.ObservationAmbiguous } failed] &&
            failed.Source.DocumentId == row.DocumentId && failed.Source.Sheet == view.Lines[0].Source.Sheet &&
            failed.Source.Cells.SequenceEqual(view.Lines[0].Source.Cells) &&
            untouched is { TotalValue: 25m, EvidenceCoveragePercent: 0m, PriorityIndex: 0 },
            "Ambiguous navigation must retain the material, weights and original citation.");
    }

    /// <summary>Capture one evaluation instant whose producer offset crosses a calendar boundary.</summary>
    private sealed class EvidenceClock : TimeProvider
    {
        internal int Calls { get; private set; }

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow()
        {
            Calls++;
            return new(2031, 1, 1, 23, 58, 0, TimeSpan.FromHours(-5));
        }
    }
}
