namespace HackthonSpurs.Application.Queries;

/// <summary>Validated selection of one private collection, ordering and bounded query context.</summary>
public sealed record EvidenceDirectoryFilter(string Collection, string Sort, string? Search, string? Status,
    string? Kind, Guid? DocumentId, string? ScopeKey, int Limit);
