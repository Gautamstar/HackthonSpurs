using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Only safe independently reviewed source qualifications; absent metadata is not inferred.</summary>
internal sealed record ProductSourceMetadata(string? DocumentType, string? DocumentDate, string? ValidTo, bool Conflict,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ValidFrom = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CertificateRestriction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ProductValue>? CertificateProofs = null);
