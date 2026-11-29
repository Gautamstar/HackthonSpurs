namespace HackthonSpurs.Application.Queries;

/// <summary>One workspace-wide document count split into mutually exclusive provisional reading outcomes.</summary>
public sealed record WorkspaceAutomationSummary(long TotalDocuments, long AvailableDocuments, long PartialDocuments,
    long PendingDocuments, long UnavailableDocuments, long UnclassifiedDocuments);
