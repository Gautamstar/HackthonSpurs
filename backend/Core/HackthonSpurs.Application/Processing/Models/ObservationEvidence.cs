namespace HackthonSpurs.Application.Processing;

/// <summary>A verbatim excerpt and its location in the immutable reading, not a verified fact.</summary>
public sealed record ObservationEvidence(ObservationLocator Locator, string Excerpt, string? CellSource = null);
