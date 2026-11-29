using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>Contrast one concrete value pair, citing both observations instead of joining by similarity.</summary>
public sealed record ApplicabilityCheck(string Field, bool Equal, IReadOnlyList<ObservationEvidence> Source,
    IReadOnlyList<ObservationEvidence> Target);
