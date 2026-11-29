using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>Private relation inputs read from the projected source, never a saved relationship.</summary>
public sealed record ApplicabilityRow(ApplicabilityReference Reference, string? ScopeKey,
    IReadOnlyList<ObservationField> Fields);
