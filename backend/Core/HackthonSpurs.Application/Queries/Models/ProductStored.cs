namespace HackthonSpurs.Application.Queries;

/// <summary>A durable mutation result and its internal operation replay fingerprint.</summary>
public sealed record ProductStored<T>(T Value, string Fingerprint);
