namespace HackthonSpurs.Application.Queries;

/// <summary>A nonnegative document count for one current durable observation status.</summary>
public sealed record WorkspaceAutomationStatusCount(string Status, long Documents);
