namespace HackthonSpurs.Application.Queries;

/// <summary>An exact receipt and a bounded set of reviewed assertions identifying one physical row.</summary>
public sealed record ProductSourceRef(Guid DocumentId, IReadOnlyList<ProductAssertionRef> Assertions);
