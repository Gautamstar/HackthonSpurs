namespace HackthonSpurs.Application.Queries;

/// <summary>One account's persisted head with a server-generated immutable source pin.</summary>
public sealed record WorkContinuationHead(int Version, WorkContinuationTarget? Target, string? SourceFingerprint);
