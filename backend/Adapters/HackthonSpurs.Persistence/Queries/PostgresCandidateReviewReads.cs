using System.Text.Json;
using HackthonSpurs.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Read bounded, no-tracking audit views without reinterpreting their saved evidence.</summary>
/// <param name="db">Request-scoped document database.</param>
public sealed class PostgresCandidateReviewReads(DocumentsDb db) : ICandidateReviewReads
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, ReviewDecision>> GetLatestAsync(Guid documentId,
        IReadOnlyList<string> assertionIds, CancellationToken ct)
    {
        // Seek the composite primary key backward once per requested ID; never rank whole histories.
        var rows = await db.ReviewDecisions.FromSqlRaw("""
            SELECT head.* FROM unnest({0}::character varying[]) AS target(assertion_id)
            CROSS JOIN LATERAL (
                SELECT * FROM candidate_review_decisions AS event
                WHERE event."DocumentId" = {1} AND event."AssertionId" = target.assertion_id
                ORDER BY event."Version" DESC LIMIT 1
            ) AS head
            """, assertionIds.ToArray(), documentId).AsNoTracking().ToListAsync(ct);
        return rows.ToDictionary(item => item.AssertionId, item => item.View(), StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public async Task<ReviewDetail?> GetSavedAsync(ReviewTarget target, int afterVersion, int limit, CancellationToken ct)
    {
        var events = db.ReviewDecisions.AsNoTracking()
            .Where(row => row.DocumentId == target.DocumentId && row.AssertionId == target.AssertionId);
        var snapshot = await (
            from head in events.OrderByDescending(row => row.Version).Take(1)
            join stored in db.ReviewSources.AsNoTracking() on new { head.DocumentId, head.AssertionId }
                equals new { stored.DocumentId, stored.AssertionId }
            select new { stored.SourceJson, stored.ProjectionVersion, Latest = head })
            .SingleOrDefaultAsync(ct);
        if (snapshot is null) return null;
        var latest = snapshot.Latest;
        var page = await events.Where(row => row.Version > afterVersion && row.Version <= latest.Version)
            .OrderBy(row => row.Version).Take(limit).ToListAsync(ct);
        var source = JsonSerializer.Deserialize<CandidateAssertion>(snapshot.SourceJson)!;
        int? next = page.Count > 0 && page[^1].Version < latest.Version ? page[^1].Version : null;
        return new(target.DocumentId, target.AssertionId, snapshot.ProjectionVersion, source, latest.Version,
            latest.View(), page.Select(row => row.View()).ToArray(), next);
    }
}
