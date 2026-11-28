using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Run one durable private-copy attempt independently of document processing.</summary>
/// <param name="jobs">Lease-aware mirror outbox.</param>
/// <param name="writer">Adapter that verifies and writes the original.</param>
public sealed class ProcessOriginalMirror(IOriginalMirrorJobs jobs, IOriginalMirrorWriter writer)
{
    /// <summary>Claim a job, bound its upload and schedule retry on failure. Shutdown via ct leaves a recoverable lease.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        var claim = await jobs.ClaimAsync(Policy.MirrorLeaseSeconds, ct);
        if (claim is null) return false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Policy.MirrorTimeoutSeconds));
        bool success;
        try { success = await writer.TryCopyAsync(claim, timeout.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { success = false; }
        ct.ThrowIfCancellationRequested();
        var delay = (int)Math.Min(claim.Attempt, Policy.MirrorMaxRetrySeconds / Policy.MirrorRetrySeconds)
            * Policy.MirrorRetrySeconds;
        await jobs.FinishAsync(claim, success, delay, ct);
        return true;
    }
}
