namespace HackthonSpurs.Application.Queries;

/// <summary>Latest approved value with original candidate evidence and the conservative reliance restriction.</summary>
public sealed record ProductComparisonSource(Guid LinkId, Guid DocumentId, string AssertionId, int Version,
    string Value, string? Unit, CandidateAssertion Source, bool EligibleForReliance, string? Restriction,
    Guid ActorId, DateTimeOffset DecidedAt,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ProductCertificateProof? Certificate = null);
