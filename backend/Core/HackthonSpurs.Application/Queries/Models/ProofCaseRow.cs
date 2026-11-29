using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>Display one exact private case operand without inferring missing printed identities.</summary>
public sealed record ProofCaseRow(Guid DocumentId, int ProjectionVersion, string RowKey, string SourceFingerprint,
    ObservationLocator Locator, string Kind, string? ProductKey, string? Revision, string? LineKey, string? PartId,
    string? SupplierId, string? LotId, IReadOnlyList<ProofCaseClaim> Assertions);
