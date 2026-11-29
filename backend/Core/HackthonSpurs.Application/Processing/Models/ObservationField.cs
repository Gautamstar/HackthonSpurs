namespace HackthonSpurs.Application.Processing;

/// <summary>Preserve a source value even when a normalization or comparison is not defensible.</summary>
public sealed record ObservationField(string Field, string? Literal, string? Normalized, string? Unit,
    string Status, IReadOnlyList<ObservationEvidence> Evidence);
