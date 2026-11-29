namespace HackthonSpurs.Application.Queries;

/// <summary>One retained native input line, its located costs and separate reviewed product-origin evidence.</summary>
public sealed record TrackerInput(string? LineId, string? PartId, string? Description, decimal? Quantity, string? Unit,
    string? LotId, string? SupplierId, string? Supplier, ValueTrackerAmount? UnitCost, ValueTrackerAmount? ExtendedCost,
    ValueTrackerCitation Source, Guid? ProofLineId, string OriginStatus, string? OriginCountry, string? OriginIssue,
    IReadOnlyList<TrackerOriginProof> OriginProofs, ValueTrackerHsHint? SuggestedHs = null,
    TrackerObservationPointer? Observation = null, string? ObservationIssue = null);
