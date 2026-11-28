namespace HackthonSpurs.Application.Queries;

/// <summary>Reading availability and, for a valid published result, its candidate projection.</summary>
public sealed record CandidateProjectionView(ReadingAvailability Availability, CandidateProjection? Projection = null,
    bool LimitExceeded = false);
