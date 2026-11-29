namespace HackthonSpurs.Application.Queries;

/// <summary>A product and released revision read from one attributable worksheet in the selected receipt.</summary>
public sealed record ValueTrackerScope(string ProductKey, string Revision, string? DrawingId, string? Status,
    ValueTrackerCitation Source);
