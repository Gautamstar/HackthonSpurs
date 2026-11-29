using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Lease one immutable document publication and atomically persist its provisional read model.</summary>
/// <param name="data">The database used by the reading and projection queues.</param>
public sealed class PostgresObservationJobs(NpgsqlDataSource data) : IObservationJobs
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public async Task SeedMissingAsync(CancellationToken cancellationToken)
    {
        await using var cmd = data.CreateCommand(ObservationJobSql.Seed);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(ObservationQueue.BatchSize);
        cmd.Parameters.AddWithValue(TimeSpan.FromSeconds(ObservationQueue.SweepSeconds));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ObservationClaim?> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var cmd = data.CreateCommand(ObservationJobSql.Claim);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(Policy.MaxAttempts);
        cmd.Parameters.AddWithValue(Guid.NewGuid());
        cmd.Parameters.AddWithValue(TimeSpan.FromSeconds(ObservationQueue.LeaseSeconds));
        cmd.Parameters.AddWithValue(ObservationQueue.MaxSourceBytes);
        cmd.Parameters.AddWithValue(ObservationQueue.Unavailable);
        cmd.Parameters.AddWithValue(Errors.LeaseExpired.Code);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken) || r.IsDBNull(1)) return null;
        string? pinned = Text(r, 3), observed = Text(r, 4), source = Text(r, 5);
        string? issue = observed is null ? ObservationQueue.SourceMissing
            : observed != pinned ? ObservationQueue.SourceChanged
            : source is null ? ObservationQueue.OverBudget : null;
        return new(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), pinned, observed, source, issue);
    }

    /// <inheritdoc />
    public async Task<bool> FinishAsync(ObservationClaim claim, ObservationCompletion completion, CancellationToken cancellationToken)
    {
        var projection = completion.Projection;
        await using var cmd = data.CreateCommand(ObservationJobSql.Finish);
        cmd.Parameters.AddWithValue(claim.Id);
        cmd.Parameters.AddWithValue(ObservationQueue.Version);
        cmd.Parameters.AddWithValue(claim.Token);
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)claim.PinnedFingerprint ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)claim.ObservedFingerprint ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(projection?.Rows ?? [], Json) });
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Interval, Value = (object?)completion.RetryDelay ?? DBNull.Value });
        cmd.Parameters.AddWithValue(projection?.Outcome ?? ObservationQueue.Unavailable);
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)projection?.ReaderVersion ?? DBNull.Value });
        IReadOnlyList<string> issues = completion.Issue is { } issue ? [issue] : projection?.Issues ?? [];
        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(issues, Json) });
        cmd.Parameters.AddWithValue(projection?.ObservedRows ?? 0);
        cmd.Parameters.AddWithValue(projection?.Rows.Count ?? 0);
        cmd.Parameters.AddWithValue(projection?.Rows.Sum(row => row.Fields.Count) ?? 0);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>Return a nullable string field from the reader at ordinal without coercion.</summary>
    private static string? Text(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
