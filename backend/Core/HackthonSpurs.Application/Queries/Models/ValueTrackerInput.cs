namespace HackthonSpurs.Application.Queries;

/// <summary>A physical component row, retaining fields that can be read even when cost or identity is missing.</summary>
public sealed record ValueTrackerInput(string? LineId, string? PartId, string? Description, decimal? Quantity, string? Unit,
    ValueTrackerAmount? UnitCost, ValueTrackerAmount? ExtendedCost, ValueTrackerCitation Source, int Row, int HeaderRow, int Block,
    string? LotId = null, string? SupplierId = null, string? Supplier = null, ValueTrackerHsHint? SuggestedHs = null);
