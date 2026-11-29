namespace HackthonSpurs.Application.Queries;

/// <summary>An immutable administrative decision with its reviewed operands, not a legal determination.</summary>
public sealed record ProductRelianceDecision(int Version, Guid OperationId, string Field, string Revision,
    string Action, string Reason, string? AssertionId, Guid ActorId, DateTimeOffset DecidedAt,
    ProductValue? ComparedBaseline, IReadOnlyList<ProductComparisonSource> ComparedSources,
    bool ComparedBaselineEligibleForReliance, string? ComparedBaselineRestriction,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Guid? SelectedLinkId = null);
