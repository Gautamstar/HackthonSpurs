namespace HackthonSpurs.Application.Queries;

/// <summary>Private scoped BOM and documentary evidence coverage, not legal origin or regional value content.</summary>
public sealed record PrivateValueTracker(string ProductKey, string Revision, Guid BomReceiptId, Guid? CostingReceiptId,
    ValueTrackerRevision? BomRevision, ValueTrackerAmount? FinishedUnitCost, string CostCompatibility, string? Currency,
    bool DenominatorComplete, decimal? TotalValue, decimal? KnownValue, decimal? RegionalValue, decimal? NonRegionalValue,
    decimal? UnknownOriginValue, decimal? EvidenceCoveragePercent, decimal? RegionalEvidencePercent,
    int CostedLineCount, int MissingCostLineCount,
    IReadOnlyList<TrackerInput> Lines, IReadOnlyList<string> Issues, DateOnly AsOf,
    TrackerCostBasisDate? CostBasisDate, int? PriorityIndex);
