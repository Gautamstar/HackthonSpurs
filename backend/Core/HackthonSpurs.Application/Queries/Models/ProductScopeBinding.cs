using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>Server-read proof scope pin, separate from the original line payload and its assertions.</summary>
public sealed record ProductScopeBinding(Guid Id, Guid BomReceiptId, int ProjectionVersion, string ScopeKey,
    string ProductKey, string Revision, string SourceFingerprint, string RowKey, ObservationLocator? Locator, bool Current);
