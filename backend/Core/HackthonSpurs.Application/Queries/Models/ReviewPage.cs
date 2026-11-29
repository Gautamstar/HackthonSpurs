using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>A bounded, ordinal slice of the current receipt's reviewable assertions.</summary>
public sealed record ReviewPage(Guid DocumentId, int ProjectionVersion, IReadOnlyList<ReviewSummary> Items, int? NextOffset,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ExtensionOmitted = false);
