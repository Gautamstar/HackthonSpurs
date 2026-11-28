namespace HackthonSpurs.Application.Processing;

/// <summary>Opaque ID, lease ownership, original integrity metadata and one-based attempt for a private copy.</summary>
public sealed record OriginalMirrorClaim(Guid Id, Guid Token, string Sha256, long Size, string MediaType, long Attempt);
