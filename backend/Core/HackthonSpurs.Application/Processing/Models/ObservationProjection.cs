namespace HackthonSpurs.Application.Processing;

/// <summary>Derived interpretation of an immutable publication, never a review or an authority record.</summary>
public sealed record ObservationProjection(string Outcome, string? ReaderVersion, IReadOnlyList<string> Issues,
    int ObservedRows, IReadOnlyList<ObservationRow> Rows);
