using HackthonSpurs.Resources;
using Npgsql;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Read the narrow source snapshot eligible for a receipt-scoped maintenance projection.</summary>
public sealed class PostgresProjectionRefreshSource(NpgsqlDataSource db)
{
    /// <summary>Read the completed and fingerprint-matched saved result for the supplied receipt.</summary>
    public async Task<(string Json, string Fingerprint)?> SourceAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("""
            SELECT j."ResultJson"::text, r.source_fingerprint
            FROM document_jobs j JOIN document_observation_runs r ON j."Id" = r.document_id
            WHERE j."Id" = $1 AND j."State" = 'Completed' AND r.projection_version = $2
              AND r.queue_state = 'terminal' AND r.outcome IN ('unclassified','partial')
              AND octet_length(j."ResultJson"::text) <= $3
              AND encode(sha256(convert_to(j."ResultJson"::text, 'UTF8')), 'hex') = r.source_fingerprint
            """);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(ObservationQueue.MaxSourceBytes);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetString(0), reader.GetString(1)) : null;
    }
}
