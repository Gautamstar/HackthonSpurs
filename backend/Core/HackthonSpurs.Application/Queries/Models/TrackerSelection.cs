namespace HackthonSpurs.Application.Queries;

/// <summary>Explicitly selected immutable native receipt(s), product key and workbook revision.</summary>
public sealed record TrackerSelection(string ProductKey, string Revision, Guid BomReceiptId, Guid? CostingReceiptId);
