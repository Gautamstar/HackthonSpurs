using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Repair one exact unreferenced provisional invoice field using its saved observation source.</summary>
public sealed class PostgresInvoiceSupplierRepair(NpgsqlDataSource db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Read immutable saved invoice text and its fingerprint for the exact receipt id.</summary>
    public async Task<(string Json, string Fingerprint)?> SourceAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("""
            SELECT j."ResultJson"::text, r.source_fingerprint
              FROM document_jobs j JOIN document_observation_runs r ON j."Id" = r.document_id
             WHERE j."Id" = $1 AND j."State" = 'Completed' AND r.projection_version = $2
               AND r.queue_state = 'terminal' AND r.outcome IN ('available','partial')
               AND octet_length(j."ResultJson"::text) <= $3
               AND encode(sha256(convert_to(j."ResultJson"::text, 'UTF8')), 'hex') = r.source_fingerprint
            """);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(ObservationQueue.MaxSourceBytes);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetString(0), reader.GetString(1)) : null;
    }

    /// <summary>Apply the narrow repair only where id's current projection exactly equals the predicted historical projection.</summary>
    /// <param name="id">One explicit local receipt; never scan the corpus.</param>
    /// <param name="fingerprint">Hash of the saved source read immediately before planning.</param>
    /// <param name="projection">Fresh deterministic projection made from that same saved source.</param>
    /// <param name="ct">Cancellation applied to locking, validation and update.</param>
    public async Task<bool> ApplyAsync(Guid id, string fingerprint, ObservationProjection projection, CancellationToken ct)
    {
        var plan = InvoiceSupplierRepairPlan.From(projection);
        if (plan is null || projection.ReaderVersion is null) return false;
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using (var locks = new NpgsqlCommand(InvoiceSupplierRepairSql.LockReferences, connection, transaction))
            await locks.ExecuteNonQueryAsync(ct);

        await using var cmd = new NpgsqlCommand(InvoiceSupplierRepairSql.Update, connection, transaction);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(fingerprint);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(plan.Before, Json));
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Issues, Json));
        cmd.Parameters.AddWithValue(projection.ReaderVersion);
        cmd.Parameters.AddWithValue(projection.Outcome);
        cmd.Parameters.AddWithValue(plan.RowKey);
        cmd.Parameters.AddWithValue(plan.FieldOrdinal);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(plan.Corrected, Json));
        if (await cmd.ExecuteScalarAsync(ct) is not true) return false;
        await transaction.CommitAsync(ct);
        return true;
    }
}
