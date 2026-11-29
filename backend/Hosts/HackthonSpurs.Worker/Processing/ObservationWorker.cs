using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HackthonSpurs.Worker.Processing;

/// <summary>Poll only the private database; no original or network provider is involved.</summary>
/// <param name="processing">Provisional observation reconciler and single-attempt use case.</param>
/// <param name="log">Logger used for safe queue diagnostics.</param>
internal sealed class ObservationWorker(ProcessObservationJob processing, ILogger<ObservationWorker> log) : BackgroundService
{
    /// <summary>Lease available work and repair one historical batch per poll interval until stopping.</summary>
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        var nextRepair = DateTimeOffset.MinValue;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                if (DateTimeOffset.UtcNow >= nextRepair)
                {
                    await processing.SeedMissingAsync(stopping);
                    nextRepair = DateTimeOffset.UtcNow.AddSeconds(Policy.PollSeconds);
                }
                if (await processing.RunOnceAsync(stopping) is { } attempt)
                {
                    log.LogInformation(ObservationQueue.JobLog, attempt.Id, attempt.Attempt, attempt.Outcome);
                    continue;
                }
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
            {
                log.LogWarning(ObservationQueue.QueueUnavailable);
            }
            await Task.Delay(TimeSpan.FromSeconds(Policy.PollSeconds), stopping);
        }
    }
}
