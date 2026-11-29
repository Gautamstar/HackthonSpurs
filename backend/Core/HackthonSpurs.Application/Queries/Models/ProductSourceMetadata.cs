using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Only safe independently reviewed source qualifications; absent metadata is not inferred.</summary>
internal sealed record ProductSourceMetadata(string? DocumentType, string? DocumentDate, string? ValidTo, bool Conflict,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ValidFrom = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CertificateRestriction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ProductValue>? CertificateProofs = null)
{
    /// <summary>A veto from the exact original workbook, not part of the approved source metadata.</summary>
    [JsonIgnore]
    internal DateOnly? ObservedWorkbookStart { get; init; }

    /// <summary>Distinguish an incompatible or withdrawn start authorization from an approved date.</summary>
    [JsonIgnore]
    internal string? WorkbookStartRestriction { get; init; }
}
