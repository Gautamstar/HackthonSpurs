namespace HackthonSpurs.Application.Queries;

/// <summary>Server-recorded properties used to verify a private original before download.</summary>
public sealed record OriginalMetadata(string Sha256, long ByteCount, string MediaType);
