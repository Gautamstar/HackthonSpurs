namespace HackthonSpurs.Application.Queries;

/// <summary>Read current document counts across the authenticated single workspace without querying receipt contents.</summary>
public interface IWorkspaceAutomationReads
{
    /// <summary>Return counts by durable status in one snapshot; ct bounds the caller's request.</summary>
    Task<IReadOnlyList<WorkspaceAutomationStatusCount>> CountAsync(CancellationToken ct);
}
