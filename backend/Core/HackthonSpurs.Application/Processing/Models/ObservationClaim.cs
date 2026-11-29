namespace HackthonSpurs.Application.Processing;

/// <summary>A leased attempt with pinned and observed fingerprints of the stored read result.</summary>
/// <param name="Id">Receipt that owns this immutable source.</param>
/// <param name="Token">Unique lease token for this attempt.</param>
/// <param name="Attempt">One-based count of processing attempts for this projection version.</param>
/// <param name="PinnedFingerprint">Digest first captured for this receipt and projection version.</param>
/// <param name="ObservedFingerprint">Digest seen on this attempt, possibly different due to source drift.</param>
/// <param name="ResultJson">Bounded persisted reading snapshot, present only for the pinned source.</param>
/// <param name="SourceIssue">Safe diagnostic code if the source cannot be projected.</param>
public sealed record ObservationClaim(Guid Id, Guid Token, int Attempt, string? PinnedFingerprint,
    string? ObservedFingerprint, string? ResultJson, string? SourceIssue);
