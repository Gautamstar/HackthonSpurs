using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Identify the currently compared claim and whether its own recorded link still authorizes tracker origin use.</summary>
public sealed record TrackerOriginAuthorization(Guid LinkId, string AssertionId, int Version, bool Eligible,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Restriction);
