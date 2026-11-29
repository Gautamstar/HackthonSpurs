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
    public Task<IReadOnlyList<ApplicabilityRow>> CandidatesAsync(ApplicabilityIdentity keys, ApplicabilityReference source,
        string targetKind, int limit, CancellationToken ct) =>
        RowsAsync(ApplicabilityObservationSql.Candidates, ct, ObservationQueue.Version, Optional(keys.Part),
            source.DocumentId, targetKind, Optional(keys.Product), Optional(keys.Line), Optional(keys.Lot), Optional(keys.Supplier), limit, source.RowKey);

    /// <inheritdoc />
    public Task<IReadOnlyList<ApplicabilityRow>> PhysicalAsync(Guid receiptId, ProductSourceLocation location,
        int limit, CancellationToken ct) => RowsAsync(ApplicabilityObservationSql.Physical, ct, receiptId,
            ObservationQueue.Version, Optional(location.Sheet), Coordinate(location.Row), Coordinate(location.Page),
            Coordinate(location.FragmentOrdinal), location.Geometry, Coordinate(location.RowLine), limit);

    /// <inheritdoc />
    public Task<IReadOnlyList<ApplicabilityLink>> ForLineAsync(Guid id, int limit, CancellationToken ct) =>
        LinksAsync("""
            SELECT jsonb_build_object('line', line.payload, 'link', link.payload)::text AS "Value"
            FROM private_product_links link JOIN private_product_lines line ON line.id = link.line_id
            WHERE line.id = {0} ORDER BY link.id LIMIT {1}
            """, ct, id, limit);

    /// <inheritdoc />
    public Task<IReadOnlyList<ApplicabilityLink>> ForSourceAsync(ApplicabilityReference source, int limit, CancellationToken ct)
    {
        var locator = source.Locator;
        return LinksAsync("""
            SELECT jsonb_build_object('line', line.payload, 'link', link.payload)::text AS "Value"
            FROM private_product_links link JOIN private_product_lines line ON line.id = link.line_id
            WHERE link.source_document_id = {0} AND
              CASE WHEN {1}::text IS NOT NULL THEN link.payload->'location'->>'sheet' = {1}
                      AND link.payload->'location'->>'row' = {2}
                  ELSE link.payload->'location'->>'page' = {3} AND link.payload->'location'->>'fragmentOrdinal' = {4}
                      AND link.payload->'location'->>'rowLine' = {5}
                      AND COALESCE((link.payload->'location'->>'geometry')::boolean, false) = {6}
                  END
            ORDER BY link.id LIMIT {7}
            """, ct, source.DocumentId, Optional(locator.Sheet), Coordinate(locator.Row), Coordinate(locator.Page),
            Coordinate(locator.Fragment), Coordinate(locator.Line ?? locator.Row), locator.Line is null, limit);
    }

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

    /// <summary>Deserialize link and baseline payloads selected by the given fixed SQL and bound parameters.</summary>
    private async Task<IReadOnlyList<ApplicabilityLink>> LinksAsync(string query, CancellationToken ct, params object[] parameters)
    {
        var raw = await db.Database.SqlQueryRaw<string>(query, parameters).ToArrayAsync(ct);
        return raw.Select(ProductProofJson.Read<ApplicabilityLink>).ToArray();
    }

    /// <summary>Bind text or typed null without guessing a database parameter type.</summary>
    private static NpgsqlParameter Optional(string? value) => new()
        { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)value ?? DBNull.Value };

    /// <summary>Bind an observed physical coordinate using the same invariant representation as JSON.</summary>
    private static NpgsqlParameter Coordinate(int? value) => Optional(value?.ToString(CultureInfo.InvariantCulture));
}
