namespace HackthonSpurs.Application.Queries;

/// <summary>Carry the exact native BOM receipt, printed product key and revision into the tracker.</summary>
public sealed record ApplicabilityTrackerScope(Guid BomReceiptId, string ProductKey, string Revision);
