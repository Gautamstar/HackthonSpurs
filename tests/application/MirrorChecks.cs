using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class MirrorChecks
{
    /// <summary>Check idle, capped retry, successful acknowledgment and shutdown without publishing the lease.</summary>
    internal static async Task RunAsync()
    {
        var port = new MirrorProbe();
        var service = new ProcessOriginalMirror(port, port);
        Check.Require(!await service.RunOnceAsync(default) && port.Writes == 0, "No lease must mean no copy.");
        port.Claim = new(Guid.NewGuid(), Guid.NewGuid(), "unused", 1, "text/csv", long.MaxValue);
        Check.Require(await service.RunOnceAsync(default) && port.Finished == false
            && port.Delay == Policy.MirrorMaxRetrySeconds, "Repeated failure must cap the retry delay.");
        port.Success = true;
        Check.Require(await service.RunOnceAsync(default) && port.Finished == true, "Only acknowledged copies may finish.");
        using var stop = new CancellationTokenSource();
        port.OnWrite = stop.Cancel;
        port.Finished = null;
        try { await service.RunOnceAsync(stop.Token); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Check.Require(port.Finished == null, "Shutdown must leave the lease recoverable.");
            return;
        }
        throw new InvalidOperationException("Expected cancellation.");
    }

    private sealed class MirrorProbe : IOriginalMirrorJobs, IOriginalMirrorWriter
    {
        public OriginalMirrorClaim? Claim { get; set; }
        public int Writes { get; private set; }
        public bool Success { get; set; }
        public bool? Finished { get; set; }
        public int Delay { get; private set; }
        public Action? OnWrite { get; set; }

        public Task<OriginalMirrorClaim?> ClaimAsync(int leaseSeconds, CancellationToken ct) => Task.FromResult(Claim);

        public Task<bool> TryCopyAsync(OriginalMirrorClaim claim, CancellationToken ct)
        {
            Writes++;
            OnWrite?.Invoke();
            return Task.FromResult(Success);
        }

        public Task FinishAsync(OriginalMirrorClaim claim, bool success, int retrySeconds, CancellationToken ct)
        {
            Finished = success;
            Delay = retrySeconds;
            return Task.CompletedTask;
        }
    }
}
