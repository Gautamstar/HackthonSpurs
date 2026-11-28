using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Locate an excerpt on one original page or in one stored workbook cell.</summary>
public sealed record CandidateLocator(string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Page = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sheet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Range = null);
