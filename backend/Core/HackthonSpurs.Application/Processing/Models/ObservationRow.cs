namespace HackthonSpurs.Application.Processing;

/// <summary>Provisional business or unclassified source row at a stable version-local coordinate.</summary>
public sealed record ObservationRow(string RowKey, string Kind, string? ScopeKey, string? Label,
    ObservationLocator Locator, IReadOnlyList<ObservationField> Fields, IReadOnlyList<string> Issues);
