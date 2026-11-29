namespace HackthonSpurs.Application.Queries;

/// <summary>Current comparable values and a bounded recent decision history for one specific field.</summary>
public sealed record ProductComparison(string Field, string Status, string Revision, ProductValue? Baseline,
    IReadOnlyList<ProductComparisonSource> Sources, ProductRelianceDecision? Decision,
    IReadOnlyList<ProductRelianceDecision> History, bool BaselineEligibleForReliance, string? BaselineRestriction)
{
    /// <summary>Keep a superseded scoped choice uncredited until a new decision considers the changed opposing basis.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool OpposingOriginDecisionStale { get; init; }
}
