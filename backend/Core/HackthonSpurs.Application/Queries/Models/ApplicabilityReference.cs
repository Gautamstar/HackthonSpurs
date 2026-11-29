using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>Locate one exact row within the immutable version of its private document projection.</summary>
public sealed record ApplicabilityReference(Guid DocumentId, int ProjectionVersion, string SourceFingerprint,
    string RowKey, string Kind, ObservationLocator Locator, string? Label, ApplicabilityTrackerScope? TrackerScope = null);
