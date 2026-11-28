namespace HackthonSpurs.Application.Queries;

/// <summary>An administrative association between one physical source row and one private BOM line.</summary>
public sealed record ProductLink(Guid Id, Guid OperationId, string Reason, Guid ActorId, DateTimeOffset CreatedAt,
    ProductSourceRef Source, bool Active = true, string? DocumentType = null, string? DocumentDate = null,
    string? ValidTo = null, ProductSourceLocation? Location = null);
