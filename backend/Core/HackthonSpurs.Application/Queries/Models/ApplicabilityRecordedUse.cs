namespace HackthonSpurs.Application.Queries;

/// <summary>A recorded administrator linkage; its current documentary usability remains independently qualified.</summary>
public sealed record ApplicabilityRecordedUse(Guid LinkId, Guid LineId, ApplicabilityReference? Target,
    ApplicabilityTrackerScope? TrackerScope, string State, IReadOnlyList<string> Reasons, DateTimeOffset RecordedAt,
    Guid EvidenceDocumentId, ProductIdentity TargetIdentity, IReadOnlyList<ProductAssertionRef> SourceAssertions,
    ProductSourceLocation? CounterpartLocation);
