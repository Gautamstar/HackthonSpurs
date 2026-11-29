namespace HackthonSpurs.Application.Queries;

/// <summary>Bounded ordered entries, a subsequent anchor when present, and whether an input anchor still resolves.</summary>
public sealed record EvidenceDirectoryPage(IReadOnlyList<EvidenceDirectoryItem> Items, string? NextAnchor,
    bool AnchorFound);
