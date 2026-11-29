using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Receipt-local append for components derived solely from an immutable printed BOM reading.</summary>
public sealed class PostgresPrintedBomRefresh(NpgsqlDataSource db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Append cited BOM components for id only while the stored fingerprint and all earlier rows match.</summary>
    public async Task<bool> ApplyAsync(Guid id, string fingerprint, ObservationProjection projection, CancellationToken ct)
    {
        if (projection.Outcome is not (ObservationWire.Partial or ObservationWire.Available) ||
            projection.ReaderVersion is null || projection.ObservedRows != projection.Rows.Count)
            return false;
        var prefix = projection.Rows.TakeWhile(row =>
            !row.RowKey.EndsWith(PrintedBom.KeySuffix, StringComparison.Ordinal)).Count();
        if (prefix == 0 || prefix == projection.Rows.Count ||
            projection.Rows.Skip(prefix).Any(row => row.Kind != ObservationWire.Material ||
                !row.RowKey.EndsWith(PrintedBom.KeySuffix, StringComparison.Ordinal)) ||
            projection.Rows.Select(row => row.RowKey).Distinct(StringComparer.Ordinal).Count() != projection.Rows.Count)
            return false;

        await using var cmd = db.CreateCommand(PrintedBomRefreshSql.Append);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(fingerprint);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Rows, Json));
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(projection.Issues, Json));
        cmd.Parameters.AddWithValue(projection.ReaderVersion);
        cmd.Parameters.AddWithValue(prefix);
        cmd.Parameters.AddWithValue(PrintedBom.KeySuffix);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }
}
