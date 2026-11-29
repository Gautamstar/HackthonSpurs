namespace HackthonSpurs.Application.Queries;

/// <summary>Current documentary origin classification, including an explicit reason when unresolved.</summary>
internal sealed record TrackerOrigin(string Status, string? Country, string? Issue, IReadOnlyList<TrackerOriginProof> Proofs);
