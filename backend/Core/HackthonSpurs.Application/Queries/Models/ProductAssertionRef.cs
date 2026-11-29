namespace HackthonSpurs.Application.Queries;

/// <summary>A reviewed candidate assertion and the expected version of its latest decision.</summary>
public sealed record ProductAssertionRef(string AssertionId, int Version);
