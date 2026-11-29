namespace HackthonSpurs.Application.Queries;

/// <summary>The authoritative identity of one private BOM line, with optional worked lot and supplier keys.</summary>
public sealed record ProductIdentity(string ProductId, string LineId, string PartId,
    string? LotId = null, string? SupplierId = null);
