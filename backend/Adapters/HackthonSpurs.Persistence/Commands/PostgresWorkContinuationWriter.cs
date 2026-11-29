using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Commands;

/// <summary>Authorize and serialize continuations using existing workspace/session locks; write no business evidence.</summary>
/// <param name="db">Request-scoped Postgres context shared with the source query ports.</param>
/// <param name="clock">UTC clock for revalidating expiry and recording the operation instant.</param>
public sealed class PostgresWorkContinuationWriter(DocumentsDb db, TimeProvider clock) : IWorkContinuationWriter
{
    /// <inheritdoc />
    public async Task<ReviewResult<WorkContinuationReceipt>> ApplyAsync(Guid accountId, string sessionDigest,
        WorkContinuationChange change, string fingerprint, Func<WorkContinuationTarget, CancellationToken, Task<string?>> resolve,
        CancellationToken ct)
    {
        await using var transaction = await WorkspaceWriteLock.AcquireAsync(db, ct);
        // Revalidate after acquiring the existing account-writer fence. Hold the session row until commit to order logout.
        var role = await LockSessionRoleAsync(accountId, sessionDigest, ct);
        if (role is null) return new(Error: Errors.AuthenticationRequired);
        if (role != Wire.AdminRole) return new(Error: Errors.Forbidden);

        var existing = await FindOperationAsync(accountId, change.OperationId, ct);
        if (existing is not null)
            return existing.Fingerprint == fingerprint ? new(new(existing.Version)) :
                new(Error: Errors.WorkContinuationOperationConflict);

        var version = (await db.Database.SqlQueryRaw<int>("""
            SELECT version AS "Value" FROM workspace_work_continuations WHERE account_id={0}
            """, accountId).ToArrayAsync(ct)).SingleOrDefault();
        if (version != change.ExpectedVersion || version == int.MaxValue)
            return new(Error: Errors.WorkContinuationVersionConflict);

        string? source = null;
        if (change.Target is { } target)
        {
            // The same receipt lock serializes current review decisions and publication of observations.
            var receipt = await db.Database.SqlQueryRaw<Guid>("""
                SELECT "Id" FROM document_jobs WHERE "Id" = {0} FOR NO KEY UPDATE
                """, target.DocumentId).ToArrayAsync(ct);
            if (receipt.Length != 1 || (source = await resolve(target, ct)) is null)
                return new(Error: Errors.WorkContinuationTargetUnavailable);
        }

        await SaveAsync(accountId, change, fingerprint, source, version + 1, ct);
        await transaction.CommitAsync(ct);
        return new(new(version + 1));
    }

    /// <summary>Read the active role for accountId and the exact request digest while preventing concurrent logout.</summary>
    private async Task<string?> LockSessionRoleAsync(Guid accountId, string digest, CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<string>("""
            SELECT u."Role" AS "Value" FROM workspace_sessions s JOIN workspace_users u ON u."Id"=s."UserId"
            WHERE s."Digest"={0} AND s."UserId"={1} AND u."Active" AND s."ExpiresAt">{2}
            FOR SHARE OF s
            """, digest, accountId, clock.GetUtcNow()).ToArrayAsync(ct)).SingleOrDefault();

    /// <summary>Look up only this account's immutable operationId and return no previous target data.</summary>
    private async Task<StoredOperation?> FindOperationAsync(Guid accountId, Guid operationId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT jsonb_build_object('version',applied_version,'fingerprint',request_fingerprint)::text AS "Value"
            FROM workspace_work_continuation_ops WHERE account_id={0} AND operation_id={1}
            """, accountId, operationId).ToArrayAsync(ct);
        return rows is [var stored] ? ProductProofJson.Read<StoredOperation>(stored) : null;
    }

    /// <summary>Replace this account's sole active target and journal the allocated version in one SQL statement.</summary>
    private async Task SaveAsync(Guid accountId, WorkContinuationChange change, string fingerprint, string? source,
        int version, CancellationToken ct)
    {
        var pin = new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)source ?? DBNull.Value };
        var target = new NpgsqlParameter
        {
            NpgsqlDbType = NpgsqlDbType.Jsonb,
            Value = change.Target is null ? DBNull.Value : ProductProofJson.Write(change.Target)
        };
        await db.Database.ExecuteSqlRawAsync("""
            WITH updated AS (
                INSERT INTO workspace_work_continuations (account_id, version, target, source_fingerprint, saved_at)
                VALUES ({0}, {1}, {2}, {3}, {4})
                ON CONFLICT (account_id) DO UPDATE SET version=EXCLUDED.version, target=EXCLUDED.target,
                    source_fingerprint=EXCLUDED.source_fingerprint, saved_at=EXCLUDED.saved_at
                RETURNING account_id,version
            )
            INSERT INTO workspace_work_continuation_ops (account_id, operation_id, request_fingerprint, applied_version)
            SELECT account_id,{5},{6},version FROM updated
            """, [accountId, version, target, pin, clock.GetUtcNow(), change.OperationId, fingerprint], ct);
    }

    /// <summary>Navigation operation receipt only; replay cannot resurrect a prior target.</summary>
    private sealed record StoredOperation(int Version, string Fingerprint);
}
