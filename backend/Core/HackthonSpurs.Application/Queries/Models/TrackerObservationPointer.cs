namespace HackthonSpurs.Application.Queries;

/// <summary>A verified navigation address for one material in the current immutable business publication.</summary>
public sealed record TrackerObservationPointer(Guid DocumentId, int ProjectionVersion, string RowKey, string SourceFingerprint);
