namespace HackthonSpurs.Application.Processing;

public interface IOriginalMirrorJobs
{
    /// <summary>Lease one due job for leaseSeconds, or return null; ct cancels database I/O.</summary>
    Task<OriginalMirrorClaim?> ClaimAsync(int leaseSeconds, CancellationToken ct);

    /// <summary>Record success or defer claim by retrySeconds only while its lease is current; ct cancels I/O.</summary>
    Task FinishAsync(OriginalMirrorClaim claim, bool success, int retrySeconds, CancellationToken ct);
}
