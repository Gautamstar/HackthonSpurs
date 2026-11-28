using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Retain verbatim stored text with the precise page or cell where it was read.</summary>
public sealed record CandidateEvidence(CandidateLocator Locator, string Excerpt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CellSource = null);
