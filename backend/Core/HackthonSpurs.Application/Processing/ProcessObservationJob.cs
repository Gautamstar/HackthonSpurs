using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Derive a durable provisional result from an already stored reading; never reopen the original.</summary>
/// <param name="jobs">Versioned projection queue and fenced publication port.</param>
public sealed class ProcessObservationJob(IObservationJobs jobs)
{
    /// <summary>Repair eligible historical and mixed-version completions in one bounded step.</summary>
    /// <param name="stopping">Cancellation from the poller.</param>
    public Task SeedMissingAsync(CancellationToken stopping) => jobs.SeedMissingAsync(stopping);

    /// <summary>Process one leased result or report an idle queue without making a new reading request.</summary>
    /// <param name="stopping">Cancellation from the poller.</param>
    public async Task<JobAttemptReport?> RunOnceAsync(CancellationToken stopping)
    {
        var claim = await jobs.ClaimAsync(stopping);
        if (claim is null) return null;
        var completion = Project(claim, stopping);
        var saved = await jobs.FinishAsync(claim, completion, stopping);
        return new(claim.Id, claim.Attempt,
            saved ? completion.Issue ?? completion.Projection!.Outcome : Wire.LeaseLost);
    }

    /// <summary>Apply deterministic parsing to a bounded claim and retry only an expired processing deadline.</summary>
    /// <param name="claim">Owned source snapshot and diagnostics.</param>
    /// <param name="stopping">Cancellation from the poller, distinct from the per-attempt timeout.</param>
    private static ObservationCompletion Project(ObservationClaim claim, CancellationToken stopping)
    {
        if (claim.ResultJson is not { } json)
            return new(null, claim.SourceIssue ?? ObservationQueue.SourceMissing);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        deadline.CancelAfter(TimeSpan.FromSeconds(ObservationQueue.ProcessingSeconds));
        try
        {
            var projection = DocumentObservationParser.Project(claim.Id, json, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            return new(projection);
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return new(null, Errors.DocumentTimeout.Code,
                RetrySchedule.AfterFailure(true, true, claim.Attempt));
        }
    }
}
