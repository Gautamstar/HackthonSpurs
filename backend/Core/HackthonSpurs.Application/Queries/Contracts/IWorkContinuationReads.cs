namespace HackthonSpurs.Application.Queries;

public interface IWorkContinuationReads
{
    /// <summary>Locate the private head for the already authenticated accountId only.</summary>
    Task<WorkContinuationHead?> FindAsync(Guid accountId, CancellationToken ct);

    /// <summary>Execute read in one read-only snapshot with cancellation propagated to child queries.</summary>
    Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct);
}
