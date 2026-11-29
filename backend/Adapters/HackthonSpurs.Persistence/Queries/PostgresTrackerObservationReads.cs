using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Read stable business row addresses without changing tracker proof, original cells or publication state.</summary>
/// <param name="db">The request-scoped DbContext, sharing the tracker snapshot.</param>
public sealed class PostgresTrackerObservationReads(DocumentsDb db) : ITrackerObservationReads
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<TrackerObservationMatch>> MatchAsync(TrackerObservationBatch batch, CancellationToken ct)
    {
        if (batch.Rows.Count == 0) return [];
        var matches = await db.Database.SqlQueryRaw<string>(TrackerObservationSql.Match,
            batch.DocumentId, ObservationQueue.Version, batch.Sheet, batch.ProductKey, batch.Revision,
            batch.HeaderRow, batch.Block, batch.LastColumn, batch.LineColumn, batch.PartColumn,
            ProductProofJson.Write(batch.Rows), Wire.Cells, ObservationWire.Material, CandidateFields.LineId,
            CandidateFields.PartId, CandidateFields.ProductId, TrackerWire.Revision, CandidateLexicon.Candidate,
            WorkbookFormat.Literal, ValueTrackerWire.ObservationUnavailable, ValueTrackerWire.ObservationAmbiguous).ToArrayAsync(ct);
        return matches.Select(ProductProofJson.Read<TrackerObservationMatch>).ToArray();
    }
}
