namespace HackthonSpurs.Application.Queries;

/// <summary>Internal physical row selection supplied by the exact published native workbook block.</summary>
public sealed record TrackerObservationAnchor(int Row, int? FirstCellColumn, string? LineId, string? PartId);
