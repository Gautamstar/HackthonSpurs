using System.Data;
using HackthonSpurs.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Resolve one authorized account's head and read target context from the same database snapshot.</summary>
/// <param name="db">Request-scoped context shared with observation and review sources.</param>
public sealed class PostgresWorkContinuationReads(DocumentsDb db) : IWorkContinuationReads
{
    /// <inheritdoc />
    public async Task<WorkContinuationHead?> FindAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT jsonb_build_object('version',version,'target',target,'sourceFingerprint',source_fingerprint)::text AS "Value"
            FROM workspace_work_continuations WHERE account_id={0}
            """, accountId).ToArrayAsync(ct);
        return rows is [var row] ? ProductProofJson.Read<WorkContinuationHead>(row) : null;
    }

    /// <inheritdoc />
    public async Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var result = await read(ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
