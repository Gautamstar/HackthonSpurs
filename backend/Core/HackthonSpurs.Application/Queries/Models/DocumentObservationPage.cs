using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>Current technical reading and provisional business publication with a page of cited rows.</summary>
public sealed record DocumentObservationPage(Guid DocumentId, string ReadingState, string Status, string? FailureCode,
    string MediaType, bool SendToOcr, DateTimeOffset CreatedAt, int ProjectionVersion, string? SourceFingerprint,
    string? ReaderVersion, string[] Issues, int ObservedRows, int RowCount, int FieldCount,
    ObservationRow[] Items, int? NextOrdinal, bool FingerprintMatches = true);
