using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>One versioned private directory entry, with physically located provisional fields and no proof decision.</summary>
public sealed record EvidenceDirectoryItem(string Id, Guid DocumentId, int? ProjectionVersion, string? RowKey,
    string? ScopeKey, string Kind, string? Label, ObservationLocator? Locator, string ReadingState, string Status,
    string MediaType, DateTimeOffset CreatedAt, int? ScopeCount, IReadOnlyList<string> Issues, IReadOnlyList<ObservationField> Fields);
