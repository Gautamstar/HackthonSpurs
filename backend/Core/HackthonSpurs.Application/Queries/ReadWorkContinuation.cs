using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Resolve only the authenticated owner's active private work pointer, never a previous user's navigation.</summary>
/// <param name="reads">Private head lookup and consistent read snapshot.</param>
/// <param name="targets">Current authorization-neutral source and selector validation.</param>
public sealed class ReadWorkContinuation(IWorkContinuationReads reads, WorkContinuationTargetResolver targets)
{
    /// <summary>Return the viewer's own resumable target, or a safe state with no coordinates when inaccessible.</summary>
    public Task<WorkContinuationView> ExecuteAsync(UserView viewer, CancellationToken ct) =>
        !viewer.Active || viewer.Role != Wire.AdminRole
            ? Task.FromResult(new WorkContinuationView(0, WorkContinuationWire.ReadOnly, null))
            : reads.ReadSnapshotAsync(token => ReadAsync(viewer.Id, token), ct);

    /// <summary>Use the exact stored fingerprint and latest target version inside the account's read snapshot.</summary>
    private async Task<WorkContinuationView> ReadAsync(Guid accountId, CancellationToken ct)
    {
        var head = await reads.FindAsync(accountId, ct);
        if (head?.Target is not { } target) return new(head?.Version ?? 0, WorkContinuationWire.Empty, null);
        var current = await targets.ResolveAsync(target, ct);
        return current is not null && current == head.SourceFingerprint ? new(head.Version, WorkContinuationWire.Ready, target) :
            new(head.Version, WorkContinuationWire.Unavailable, null);
    }
}
