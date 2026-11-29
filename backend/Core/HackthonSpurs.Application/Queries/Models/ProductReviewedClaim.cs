namespace HackthonSpurs.Application.Queries;

/// <summary>A current original candidate and, when present, its latest immutable human decision.</summary>
internal sealed record ProductReviewedClaim(ReviewSource Source, ReviewDecision? Head);
