using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Execute a bounded, parameterized directory page against only the private metadata and observations.</summary>
/// <param name="db">Request-scoped workspace database containing the active observation generation.</param>
public sealed class PostgresEvidenceDirectoryReads(DocumentsDb db) : IEvidenceDirectoryReads
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] ActionableIssues = [ObservationWire.MissingFields, ObservationWire.Uncertain,
        ObservationWire.MixedHeader, ObservationWire.PossibleCrop, ObservationWire.MissingPriceBasis, Errors.NoReadableText.Code];

    /// <inheritdoc />
    public async Task<EvidenceDirectoryPage> ListAsync(EvidenceDirectoryFilter filter, string? after, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await using var cmd = new NpgsqlCommand(EvidenceDirectorySql.List, connection)
            {
                CommandTimeout = EvidenceDirectoryWire.QuerySeconds
            };
            Bind(cmd, filter, after);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return new([], null, false);
            var items = JsonSerializer.Deserialize<EvidenceDirectoryItem[]>(reader.GetString(1), Json) ?? [];
            return items.Length > filter.Limit
                ? new(items[..filter.Limit], items[filter.Limit - 1].Id, reader.GetBoolean(0))
                : new(items, null, reader.GetBoolean(0));
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    /// <summary>Bind the validated filter and opaque anchor as data parameters in the statement's fixed order.</summary>
    private static void Bind(NpgsqlCommand cmd, EvidenceDirectoryFilter filter, string? after)
    {
        cmd.Parameters.AddWithValue(filter.Collection);
        cmd.Parameters.AddWithValue(filter.Sort);
        Nullable(cmd, NpgsqlDbType.Text, filter.Search);
        Nullable(cmd, NpgsqlDbType.Text, filter.Status);
        Nullable(cmd, NpgsqlDbType.Text, filter.Kind);
        Nullable(cmd, NpgsqlDbType.Uuid, filter.DocumentId);
        Nullable(cmd, NpgsqlDbType.Text, filter.ScopeKey);
        cmd.Parameters.AddWithValue(filter.Limit + 1);
        Nullable(cmd, NpgsqlDbType.Text, after);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(EvidenceDirectoryWire.MaxLabelChars);
        cmd.Parameters.AddWithValue(EvidenceDirectoryWire.MaxFieldsPerItem);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Array | NpgsqlDbType.Text, ActionableIssues);
    }

    /// <summary>Send optional value at the next fixed position with a real database null and explicit type.</summary>
    private static void Nullable(NpgsqlCommand cmd, NpgsqlDbType type, object? value) =>
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = type, Value = value ?? DBNull.Value });
}
