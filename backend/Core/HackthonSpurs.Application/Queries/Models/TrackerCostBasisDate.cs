namespace HackthonSpurs.Application.Queries;

/// <summary>The explicitly printed material cost-basis date and its native source citation.</summary>
public sealed record TrackerCostBasisDate(DateOnly Date, ValueTrackerCitation Source);
