namespace HackthonSpurs.Application.Queries;

/// <summary>An immutable, authorized baseline for one product line, with its actor and original provenance.</summary>
public sealed record ProductLine(Guid Id, ProductIdentity Identity, string Basis,
    IReadOnlyList<ProductValue> Values, ProductSourceRef? Source, Guid OperationId, string Reason,
    Guid ActorId, DateTimeOffset CreatedAt, ProductSourceLocation? Location = null);
