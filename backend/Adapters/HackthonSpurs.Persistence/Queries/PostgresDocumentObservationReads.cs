using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Read one consistent snapshot of receipt, publication and fields through indexed receipt-local keys.</summary>
/// <param name="db">Scoped workspace database. No original or raw reading is selected.</param>
public sealed class PostgresDocumentObservationReads(DocumentsDb db) : IDocumentObservationReads
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string Sql = """
        WITH guard AS MATERIALIZED (
            SELECT @fingerprint IS NULL OR EXISTS (
                SELECT 1 FROM document_observation_runs run JOIN document_jobs job ON job."Id" = run.document_id
                WHERE run.document_id = @id AND run.projection_version = @version AND run.queue_state = 'terminal'
                  AND job."State" = 'Completed' AND run.source_fingerprint = @fingerprint
                  AND run.source_fingerprint = encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex')
            ) AS matched
        ), selected AS MATERIALIZED (
            SELECT * FROM document_observation_rows
            WHERE document_id = @id AND projection_version = @version AND ordinal > @after
              AND (@key IS NULL OR row_key = @key) AND (SELECT matched FROM guard)
            ORDER BY ordinal LIMIT @probe
        ), page AS MATERIALIZED (SELECT * FROM selected ORDER BY ordinal LIMIT @take)
        SELECT json_build_object(
            'documentId', j."Id", 'readingState', j."State", 'failureCode', j."FailureCode",
            'mediaType', j."MediaType", 'sendToOcr', j."SendToOcr", 'createdAt', j."CreatedAt",
            'status', coalesce(o.outcome, o.queue_state, CASE j."State"
                WHEN 'Failed' THEN 'unavailable' WHEN 'Completed' THEN 'awaiting_projection' ELSE 'awaiting_reading' END),
            'projectionVersion', @version, 'sourceFingerprint', o.source_fingerprint, 'readerVersion', o.reader_version,
            'fingerprintMatches', (SELECT matched FROM guard), 'issues', coalesce(o.issues,'[]'), 'observedRows', coalesce(o.observed_rows,0),
            'rowCount', coalesce(o.row_count,0), 'fieldCount', coalesce(o.field_count,0),
            'items', coalesce((SELECT json_agg(json_build_object(
                'rowKey', p.row_key, 'kind', p.kind, 'label', p.label, 'scopeKey', p.scope_key,
                'locator', p.locator, 'issues', p.issues, 'fields', coalesce((
                    SELECT json_agg(json_build_object('field', f.field_name, 'literal', f.literal,
                        'normalized', f.normalized, 'unit', f.unit, 'status', f.source_status,
                        'evidence', f.evidence) ORDER BY f.ordinal)
                    FROM document_observation_fields f WHERE (f.document_id, f.projection_version, f.row_key)
                        = (p.document_id, p.projection_version, p.row_key)), '[]')
            ) ORDER BY p.ordinal) FROM page p), '[]'),
            'nextOrdinal', CASE WHEN (SELECT count(*) FROM selected) > @take THEN (SELECT max(ordinal) FROM page) END
        )::text AS "Value" FROM document_jobs j LEFT JOIN document_observation_runs o
          ON o.document_id = j."Id" AND o.projection_version = @version WHERE j."Id" = @id
        """;

    /// <inheritdoc />
    public async Task<DocumentObservationPage?> ReadAsync(Guid id, int after, int limit, string? rowKey, CancellationToken ct, string? fingerprint = null)
    {
        var version = ObservationQueue.Version;
        var take = limit;
        var probe = limit + 1;
        var key = rowKey;
        var rows = await db.Database.SqlQueryRaw<string>(Sql,
            new NpgsqlParameter(nameof(id), id), new NpgsqlParameter(nameof(version), version),
            new NpgsqlParameter(nameof(after), after), new NpgsqlParameter(nameof(take), take),
            new NpgsqlParameter(nameof(probe), probe),
            new NpgsqlParameter(nameof(key), NpgsqlDbType.Text) { Value = (object?)key ?? DBNull.Value },
            new NpgsqlParameter(nameof(fingerprint), NpgsqlDbType.Text) { Value = (object?)fingerprint ?? DBNull.Value }).ToListAsync(ct);
        return rows.Count == 0 ? null : JsonSerializer.Deserialize<DocumentObservationPage>(rows[0], Json);
    }
}
