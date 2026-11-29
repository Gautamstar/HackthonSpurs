using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

public interface IWorkContinuationWriter
{
    /// <summary>Authorize the caller, fence a private change by version, and atomically register its receipt.</summary>
    /// <param name="accountId">Account resolved by server authentication.</param>
    /// <param name="sessionDigest">Request's opaque server-side session lookup; never persisted in work state or responses.</param>
    /// <param name="change">Validated save or clear and its operation identity.</param>
    /// <param name="fingerprint">Digest of the complete canonical account-scoped operation.</param>
    /// <param name="resolve">Validate a selected target and return its server source fingerprint under the write fence.</param>
    /// <param name="ct">Operation cancellation.</param>
    Task<ReviewResult<WorkContinuationReceipt>> ApplyAsync(Guid accountId, string sessionDigest, WorkContinuationChange change,
        string fingerprint, Func<WorkContinuationTarget, CancellationToken, Task<string?>> resolve, CancellationToken ct);
}
