namespace HackthonSpurs.Application.Queries;

/// <summary>A live contradiction with the exact declared-origin claim belonging to the native BOM row.</summary>
internal sealed record ProductDeclaredOriginConflict(string AssertionId, int? ReviewedVersion, string? BasisFingerprint);
