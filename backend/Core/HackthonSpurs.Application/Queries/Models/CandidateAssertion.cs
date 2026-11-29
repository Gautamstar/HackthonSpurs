using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>One unreviewed field assertion and its literal support; normalized values may be unresolved.</summary>
public sealed record CandidateAssertion(string Field, string RawValue, string? NormalizedValue, string? Unit,
    string Status, IReadOnlyList<CandidateEvidence> Evidence,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CandidateRowContext? RowContext = null);
