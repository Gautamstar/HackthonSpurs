using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>One-receipt, additive maintenance of a previously unclassified immutable publication.</summary>
public sealed class PostgresInvoiceRefresh(NpgsqlDataSource db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Read only the existing completed and fingerprint-matched result for the supplied receipt.</summary>
    public async Task<(string Json, string Fingerprint)?> SourceAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("""
            SELECT j."ResultJson"::text, r.source_fingerprint
            FROM document_jobs j JOIN document_observation_runs r ON j."Id" = r.document_id
            WHERE j."Id" = $1 AND j."State" = 'Completed' AND r.projection_version = $2
              AND r.queue_state = 'terminal' AND r.outcome = 'unclassified'
              AND octet_length(j."ResultJson"::text) <= $3
              AND encode(sha256(convert_to(j."ResultJson"::text, 'UTF8')), 'hex') = r.source_fingerprint
            """);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(ObservationQueue.MaxSourceBytes);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetString(0), reader.GetString(1)) : null;
    }

    /// <summary>Append one derived material for id only when fingerprint and every previously published value still match.</summary>
    public async Task<bool> AppendAsync(Guid id, string fingerprint, ObservationProjection projection, CancellationToken ct)
    {
        if (projection.Outcome != ObservationWire.Partial || projection.ReaderVersion is null || projection.Rows.Count < 2
            || projection.Rows[^1].Kind != ObservationWire.Material || projection.ObservedRows != projection.Rows.Count
            || projection.Rows.Count(row => row.Kind == ObservationWire.Material) != 1) return false;
        await using var cmd = db.CreateCommand(InvoiceRefreshSql.Append);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(fingerprint);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Rows, Json));
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Issues, Json));
        cmd.Parameters.AddWithValue(projection.ReaderVersion);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }
}
