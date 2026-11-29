namespace HackthonSpurs.Application.Queries;

/// <summary>Disclose that one exactly read field label has no verified value at this location.</summary>
public sealed record ObservedUnavailableValue(string Field, string Label);
