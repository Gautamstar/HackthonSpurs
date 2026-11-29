namespace HackthonSpurs.Application.Queries;

/// <summary>Return only the caller's current continuation; an unavailable target has no coordinates.</summary>
public sealed record WorkContinuationView(int Version, string State, WorkContinuationTarget? Target);
