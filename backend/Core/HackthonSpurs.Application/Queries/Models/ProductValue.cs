namespace HackthonSpurs.Application.Queries;

/// <summary>A baseline field with its original workbook assertion when the baseline came from a reviewed workbook.</summary>
public sealed record ProductValue(string Field, string Value, string? Unit = null,
    string? AssertionId = null, int? Version = null, CandidateAssertion? Source = null);
