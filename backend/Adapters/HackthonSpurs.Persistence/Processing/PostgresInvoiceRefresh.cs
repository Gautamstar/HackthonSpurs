using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>One-receipt maintenance of an invoice projection derived from an immutable publication.</summary>
public sealed class PostgresInvoiceRefresh(NpgsqlDataSource db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Publish an append or availability correction for id only if fingerprint and every existing value still match.</summary>
    public async Task<bool> ApplyAsync(Guid id, string fingerprint, ObservationProjection projection, CancellationToken ct)
    {
        if (projection.Outcome is not (ObservationWire.Partial or ObservationWire.Available)
            || projection.ReaderVersion is null || projection.Rows.Count < 2 || projection.ObservedRows != projection.Rows.Count
            || projection.Rows[^1] is not { Kind: ObservationWire.Material } item
            || !item.RowKey.EndsWith(InvoiceObservation.ItemKeySuffix, StringComparison.Ordinal) ||
            !item.Fields.Any(field => field is { Field: CandidateFields.DocumentType, Normalized: InvoiceObservation.DocumentType,
                Status: CandidateLexicon.Candidate }) || projection.Rows.Count(row => row.Kind == ObservationWire.Material) != 1)
            return false;
        await using var cmd = db.CreateCommand(InvoiceRefreshSql.Append);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(fingerprint);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Rows, Json));
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Issues, Json));
        cmd.Parameters.AddWithValue(projection.ReaderVersion);
        cmd.Parameters.AddWithValue(projection.Outcome);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Array | NpgsqlDbType.Text,
            new[] { ObservationWire.Unattributed, Errors.OcrRecordBoundariesUnverified.Code });
        return await cmd.ExecuteScalarAsync(ct) is true;
    }
}
