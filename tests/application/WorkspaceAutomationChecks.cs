using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Verify the whole-workspace summary keeps every status in exactly one non-authoritative bin.</summary>
internal static class WorkspaceAutomationChecks
{
    /// <summary>Test empty and mixed scans through the application port, including future or unsupported states.</summary>
    internal static async Task RunAsync()
    {
        using CancellationTokenSource caller = new();
        var empty = new Counts([], caller.Token);
        var emptySummary = await new WorkspaceAutomationQueries(empty).ReadAsync(caller.Token);
        Check.Require(emptySummary == new WorkspaceAutomationSummary(0, 0, 0, 0, 0, 0) && empty.Calls == 1,
            "An empty workspace returns six actual zeros in one read.");

        var mixed = new Counts(
        [
            new(ObservationWire.Available, 33), new(ObservationWire.Partial, 7),
            new(EvidenceDirectoryWire.Queued, 2), new(EvidenceDirectoryWire.Processing, 3),
            new(EvidenceDirectoryWire.AwaitingReading, 4), new(EvidenceDirectoryWire.AwaitingProjection, 5),
            new(ObservationWire.Unavailable, 6), new(ObservationWire.Unclassified, 8),
            new("future_unknown_status", 9)
        ], caller.Token);
        var summary = await new WorkspaceAutomationQueries(mixed).ReadAsync(caller.Token);
        Check.Require(summary == new WorkspaceAutomationSummary(77, 33, 7, 14, 6, 17) && mixed.Calls == 1,
            "All durable statuses partition the entire count; no future status becomes available or silently disappears.");
    }

    /// <summary>Supply only the query port's grouped results; PostgreSQL join and role behavior are integration concerns.</summary>
    private sealed class Counts(IReadOnlyList<WorkspaceAutomationStatusCount> values, CancellationToken requested) :
        IWorkspaceAutomationReads
    {
        internal int Calls { get; private set; }

        /// <inheritdoc />
        public Task<IReadOnlyList<WorkspaceAutomationStatusCount>> CountAsync(CancellationToken ct)
        {
            Check.Require(ct == requested, "The snapshot read must receive the caller's cancellation.");
            Calls++;
            return Task.FromResult(values);
        }
    }
}
