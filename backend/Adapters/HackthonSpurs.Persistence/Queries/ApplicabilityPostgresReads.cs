using System.Globalization;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Read exact private observation and product ledgers within the caller's shared database snapshot.</summary>
/// <param name="db">Request-scoped document context, shared with existing proof readers.</param>
public sealed class ApplicabilityPostgresReads(DocumentsDb db) : IApplicabilityReads
{
    /// <inheritdoc />
    public async Task<ApplicabilityRow?> RowAsync(Guid receiptId, string rowKey, CancellationToken ct) =>
        (await RowsAsync(ApplicabilityObservationSql.Exact, ct, receiptId, ObservationQueue.Version, rowKey)).SingleOrDefault();

    /// <inheritdoc />
    public async Task<bool> ReadyAsync(Guid receiptId, CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1 FROM document_observation_runs run
                JOIN document_jobs job ON job."Id" = run.document_id AND job."State" = 'Completed'
                    AND run.source_fingerprint = encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex')
                WHERE run.document_id = {0} AND run.projection_version = {1} AND run.queue_state = 'terminal'
            ) AS "Value"
            """, receiptId, ObservationQueue.Version).ToArrayAsync(ct)).Single();

    /// <inheritdoc />
    public async Task<ApplicabilityWindow> WindowAsync(ApplicabilityIdentity keys, ApplicabilityReference source,
        string? targetKind, Guid? baselineId, bool reverse, int limit, CancellationToken ct)
    {
        var baseline = new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = (object?)baselineId ?? DBNull.Value };
        var query = string.Concat(ApplicabilityRecordedSql.Edges, Environment.NewLine, ApplicabilityWindowSql.Select);
        var raw = await db.Database.SqlQueryRaw<string>(query, ObservationQueue.Version, source.RowKey, source.DocumentId,
            Optional(targetKind), Optional(keys.Part), Optional(keys.Product), Optional(keys.Line), Optional(keys.Lot),
            Optional(keys.Supplier), limit, baseline, reverse).ToArrayAsync(ct);
        return ProductProofJson.Read<ApplicabilityWindow>(raw.Single());
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ApplicabilityRow>> PhysicalAsync(Guid receiptId, ProductSourceLocation location,
        int limit, CancellationToken ct) => RowsAsync(ApplicabilityObservationSql.Physical, ct, receiptId,
            ObservationQueue.Version, Optional(location.Sheet), Coordinate(location.Row), Coordinate(location.Page),
            Coordinate(location.FragmentOrdinal), location.Geometry, Coordinate(location.RowLine), limit);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CandidateAssertion>> SavedAssertionsAsync(ProductSourceRef reference, CancellationToken ct)
    {
        var ids = reference.Assertions.Select(item => item.AssertionId).ToArray();
        var found = await db.ReviewSources.AsNoTracking().Where(source => source.DocumentId == reference.DocumentId &&
            ids.Contains(source.AssertionId)).Select(source => source.SourceJson).ToArrayAsync(ct);
        return found.Select(json => JsonSerializer.Deserialize<CandidateAssertion>(json)!).ToArray();
    }

    /// <summary>Build one bounded observation query by adding the common persisted payload to selection.</summary>
    private async Task<IReadOnlyList<ApplicabilityRow>> RowsAsync(string selection, CancellationToken ct, params object[] parameters)
    {
        var raw = await db.Database.SqlQueryRaw<string>(string.Concat(selection, Environment.NewLine,
            ApplicabilityObservationSql.Payload), parameters).ToArrayAsync(ct);
        return raw.Select(ProductProofJson.Read<ApplicabilityRow>).ToArray();
    }

    /// <summary>Bind text or typed null without guessing a database parameter type.</summary>
    private static NpgsqlParameter Optional(string? value) => new()
        { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)value ?? DBNull.Value };

    /// <summary>Bind an observed physical coordinate using the same invariant representation as JSON.</summary>
    private static NpgsqlParameter Coordinate(int? value) => Optional(value?.ToString(CultureInfo.InvariantCulture));
}
