using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Typed private row pointer without a URL, source excerpt, account ID or authority.</summary>
public sealed record WorkContinuationTarget(string Kind, Guid DocumentId, int ProjectionVersion, string RowKey,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IssueCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssertionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AssertionVersion = null);
