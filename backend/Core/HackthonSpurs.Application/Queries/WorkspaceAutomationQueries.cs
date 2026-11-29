using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Summarize current provisional reading without drawing conclusions about the evidence.</summary>
/// <param name="reads">Read-only count by durable status across the workspace's whole document collection.</param>
public sealed class WorkspaceAutomationQueries(IWorkspaceAutomationReads reads)
{
    /// <summary>Group every durable status exactly once, including unfamiliar statuses that cannot be classified.</summary>
    public async Task<WorkspaceAutomationSummary> ReadAsync(CancellationToken ct)
    {
        long available = 0, partial = 0, pending = 0, unavailable = 0, unclassified = 0;
        foreach (var count in await reads.CountAsync(ct))
        {
            switch (count.Status)
            {
                case ObservationWire.Available: available += count.Documents; break;
                case ObservationWire.Partial: partial += count.Documents; break;
                case ObservationWire.Unavailable: unavailable += count.Documents; break;
                case EvidenceDirectoryWire.Queued or EvidenceDirectoryWire.Processing or
                     EvidenceDirectoryWire.AwaitingReading or EvidenceDirectoryWire.AwaitingProjection:
                    pending += count.Documents; break;
                default: unclassified += count.Documents; break;
            }
        }
        return new(available + partial + pending + unavailable + unclassified, available, partial, pending, unavailable, unclassified);
    }
}
