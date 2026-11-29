using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Count one current reading state per admitted receipt without reading files, observation rows or history.</summary>
/// <param name="db">Request-scoped workspace database.</param>
public sealed class PostgresWorkspaceAutomationReads(DocumentsDb db) : IWorkspaceAutomationReads
{
    // The directory's status expression is identical; the real persistence test reconciles both read shapes.
    private const string Sql = """
        SELECT COALESCE(run.outcome,run.queue_state,CASE d."State" WHEN 'Failed' THEN 'unavailable'
              WHEN 'Completed' THEN 'awaiting_projection' WHEN 'Queued' THEN 'awaiting_reading'
              WHEN 'Processing' THEN 'awaiting_reading' ELSE 'unclassified' END) AS status, COUNT(*)
        FROM document_jobs d
        LEFT JOIN document_observation_runs run ON run.document_id=d."Id" AND run.projection_version=$1
        GROUP BY 1
        """;

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorkspaceAutomationStatusCount>> CountAsync(CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand(Sql, (NpgsqlConnection)db.Database.GetDbConnection())
            {
                CommandTimeout = EvidenceDirectoryWire.QuerySeconds
            };
            command.Parameters.AddWithValue(ObservationQueue.Version);
            await using var reader = await command.ExecuteReaderAsync(ct);
            List<WorkspaceAutomationStatusCount> counts = [];
            while (await reader.ReadAsync(ct)) counts.Add(new(reader.GetString(0), reader.GetInt64(1)));
            return counts;
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
