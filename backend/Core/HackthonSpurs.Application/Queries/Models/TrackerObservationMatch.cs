namespace HackthonSpurs.Application.Queries;

/// <summary>The navigation result for one native row, independent of its proof or cost.</summary>
public sealed record TrackerObservationMatch(int Row, TrackerObservationPointer? Observation, string? Issue);
