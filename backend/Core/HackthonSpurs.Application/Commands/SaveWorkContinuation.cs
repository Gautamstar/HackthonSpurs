using System.Security.Cryptography;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Save or clear a private account pointer on explicit administrator intent, not a proof action.</summary>
/// <param name="writer">Authorized account-scoped durable write and operation journal.</param>
/// <param name="targets">Resolver for the exact validated source and pending target.</param>
public sealed class SaveWorkContinuation(IWorkContinuationWriter writer, WorkContinuationTargetResolver targets)
{
    /// <summary>Validate the bounded change, bind its digest to accountId and delegate with the authenticated session digest.</summary>
    public Task<ReviewResult<WorkContinuationReceipt>> ExecuteAsync(Guid accountId, string? sessionDigest,
        WorkContinuationChange change, CancellationToken ct)
    {
        if (accountId == Guid.Empty || sessionDigest is null)
            return Task.FromResult(new ReviewResult<WorkContinuationReceipt>(Error: Errors.AuthenticationRequired));
        if (change.OperationId == Guid.Empty || change.ExpectedVersion is < 0 or int.MaxValue ||
            change.Target is { } target && !WorkContinuationRules.Valid(target))
            return Task.FromResult(new ReviewResult<WorkContinuationReceipt>(Error: Errors.InvalidWorkContinuationRequest));

        var hash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Shape = WorkContinuationWire.RequestShape, accountId, change })));
        return writer.ApplyAsync(accountId, sessionDigest, change, hash, targets.ResolveAsync, ct);
    }
}
