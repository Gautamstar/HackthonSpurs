namespace HackthonSpurs.Application.Queries;

/// <summary>Current comparable values and a bounded recent decision history for one specific field.</summary>
public sealed record ProductComparison(string Field, string Status, string Revision, ProductValue? Baseline,
    IReadOnlyList<ProductComparisonSource> Sources, ProductRelianceDecision? Decision,
    IReadOnlyList<ProductRelianceDecision> History, bool BaselineEligibleForReliance, string? BaselineRestriction);
