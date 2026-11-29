namespace HackthonSpurs.Application.Queries;

/// <summary>Keep authenticated mutation operands with the corresponding case projection.</summary>
internal sealed record ProofCaseState(ProofCaseView View, ApplicabilityRow Target, ApplicabilityRow? Source,
    ProductReviewedRow? TargetReviews, ProductReviewedRow? SourceReviews, ProductLine? Line);
