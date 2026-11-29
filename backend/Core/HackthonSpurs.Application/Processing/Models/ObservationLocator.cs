namespace HackthonSpurs.Application.Processing;

/// <summary>Original coordinates and one-based fragment or line position where available.</summary>
public sealed record ObservationLocator(string Kind, int? Page = null, string? Sheet = null, string? Range = null,
    int? Row = null, int? Column = null, int? Fragment = null, int? Line = null);
