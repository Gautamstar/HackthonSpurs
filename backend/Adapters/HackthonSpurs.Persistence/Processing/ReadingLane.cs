namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Select the disjoint predicate for a reading worker's durable queue.</summary>
public enum ReadingLane { Fixture, Workbook, Spur, LocalPdf }
