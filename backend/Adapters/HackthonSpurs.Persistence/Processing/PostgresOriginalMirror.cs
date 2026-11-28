using HackthonSpurs.Application.Processing;
using Npgsql;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Short fenced transactions for the optional mirror; never hold a connection during object upload.</summary>
/// <param name="source">Shared pool for the private document database.</param>
public sealed class PostgresOriginalMirror(NpgsqlDataSource source) : IOriginalMirrorJobs
{
    /// <summary>Lease one due job for leaseSeconds; ct cancels the database operation.</summary>
    public async Task<OriginalMirrorClaim?> ClaimAsync(int leaseSeconds, CancellationToken ct)
    {
        var token = Guid.NewGuid();
        await using var cmd = source.CreateCommand("""
            WITH due AS (
                SELECT document_id FROM original_mirror_jobs WHERE copied_at IS NULL AND eligible_at <= now()
                ORDER BY eligible_at, document_id LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            UPDATE original_mirror_jobs m SET attempts = attempts + 1, lease_token = $1,
                eligible_at = now() + make_interval(secs => $2)
            FROM due JOIN document_jobs d ON d."Id" = due.document_id
            WHERE m.document_id = due.document_id
            RETURNING m.document_id, d."Sha256", d."ByteCount", d."MediaType", m.attempts
            """);
        cmd.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = token });
        cmd.Parameters.Add(new NpgsqlParameter<int> { TypedValue = leaseSeconds });
        await using var row = await cmd.ExecuteReaderAsync(ct);
        return await row.ReadAsync(ct)
            ? new(row.GetGuid(0), token, row.GetString(1), row.GetInt64(2), row.GetString(3), row.GetInt64(4)) : null;
    }

    /// <summary>Publish only the current claim's success, or defer it by retrySeconds on failure; ct cancels I/O.</summary>
    public async Task FinishAsync(OriginalMirrorClaim claim, bool success, int retrySeconds, CancellationToken ct)
    {
        await using var cmd = source.CreateCommand("""
            UPDATE original_mirror_jobs SET copied_at = CASE WHEN $3 THEN now() ELSE NULL END,
                lease_token = NULL, eligible_at = now() + make_interval(secs => $4)
            WHERE document_id = $1 AND lease_token = $2 AND copied_at IS NULL AND eligible_at > now()
            """);
        cmd.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = claim.Id });
        cmd.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = claim.Token });
        cmd.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = success });
        cmd.Parameters.Add(new NpgsqlParameter<int> { TypedValue = retrySeconds });
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
