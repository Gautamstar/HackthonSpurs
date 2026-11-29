namespace HackthonSpurs.Application.Queries;

/// <summary>An administrative association between one physical source row and one private BOM line.</summary>
public sealed record ProductLink(Guid Id, Guid OperationId, string Reason, Guid ActorId, DateTimeOffset CreatedAt,
    ProductSourceRef Source, bool Active = true, string? DocumentType = null, string? DocumentDate = null,
    string? ValidTo = null, ProductSourceLocation? Location = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool UniquePartHsOnly = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? ValidFrom = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ProductCertificateProof? Certificate = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool ReviewedBlanketSupplier = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Guid? RenewedFrom = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<ProductAssertionRef>? QualificationAssertions = null);
