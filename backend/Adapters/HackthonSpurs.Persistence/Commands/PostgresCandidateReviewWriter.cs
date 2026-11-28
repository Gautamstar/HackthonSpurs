using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Commands;

/// <summary>Serialize appends per published receipt across API instances without blocking plain reads.</summary>
/// <param name="db">Request-scoped database context.</param>
/// <param name="clock">UTC clock for the authoritative event time.</param>
public sealed class PostgresCandidateReviewWriter(DocumentsDb db, TimeProvider clock) : ICandidateReviewWriter
{
    /// <inheritdoc />
    public async Task<ReviewReplay?> FindOperationAsync(ReviewTarget target, Guid operationId, CancellationToken ct)
    {
        var row = await Decisions(target).SingleOrDefaultAsync(row => row.OperationId == operationId, ct);
        return row is null ? null : new(row.View(), row.Fingerprint);
    }

    /// <inheritdoc />
    public async Task<ReviewResult<ReviewDecision>> AppendAsync(ReviewWrite write, CancellationToken ct)
    {
        var target = write.Source.Target;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await LockReceiptAsync(target.DocumentId, ct)) return new(Error: Errors.DocumentNotFound);

        // Recheck after acquiring the DB lock: simultaneous requests can both miss the early replay lookup.
        var replay = await FindOperationAsync(target, write.OperationId, ct);
        if (replay is not null)
            return replay.Fingerprint == write.Fingerprint ? new(replay.Decision) : new(Error: Errors.ReviewOperationConflict);

        int version = await Decisions(target).MaxAsync(row => (int?)row.Version, ct) ?? 0;
        if (version != write.ExpectedVersion) return new(Error: Errors.ReviewVersionConflict);
        if (version == 0)
        {
            db.ReviewSources.Add(new()
            {
                DocumentId = target.DocumentId,
                AssertionId = target.AssertionId,
                ProjectionVersion = write.Source.ProjectionVersion,
                SourceJson = JsonSerializer.Serialize(write.Source.Assertion)
            });
        }
        var row = Event(write, version + 1);
        db.ReviewDecisions.Add(row);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(row.View());
    }

    /// <summary>Select event rows only within the requested target; do not track queried rows.</summary>
    private IQueryable<CandidateReviewEvent> Decisions(ReviewTarget target) =>
        db.ReviewDecisions.AsNoTracking().Where(row => row.DocumentId == target.DocumentId && row.AssertionId == target.AssertionId);

    /// <summary>Take a short row lock on documentId for version checks, snapshot creation and append.</summary>
    private async Task<bool> LockReceiptAsync(Guid documentId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<Guid>(
            "SELECT \"Id\" FROM document_jobs WHERE \"Id\" = {0} FOR NO KEY UPDATE", documentId).ToListAsync(ct);
        return rows.Count == 1;
    }

    /// <summary>Build the append-only row from write at version with PostgreSQL timestamp precision.</summary>
    private CandidateReviewEvent Event(ReviewWrite write, int version)
    {
        long ticks = clock.GetUtcNow().UtcTicks;
        return new()
        {
            DocumentId = write.Source.Target.DocumentId,
            AssertionId = write.Source.Target.AssertionId,
            Version = version,
            OperationId = write.OperationId,
            Fingerprint = write.Fingerprint,
            Action = write.Action,
            CorrectedValue = write.CorrectedValue,
            CorrectedUnit = write.CorrectedUnit,
            Reason = write.Reason,
            ActorId = write.ActorId,
            DecidedAt = new(ticks - ticks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero)
        };
    }
}
