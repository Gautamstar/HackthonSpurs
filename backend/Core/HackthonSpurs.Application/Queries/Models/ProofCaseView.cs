namespace HackthonSpurs.Application.Queries;

/// <summary>Show the state of one exact input and optional source; a GET creates no decisions or reservations.</summary>
public sealed record ProofCaseView(string CaseId, string ExpectedDigest, bool WritesEnabled, ProofCaseRow Target,
    ProofCaseBaseline Baseline, IReadOnlyList<string> Blockers, IReadOnlyList<string> AvailableActions,
    ProofCaseRow? Source, ProductLineDetail? Proof, IReadOnlyList<ProofCaseAuditEvent> Events, bool EventsTruncated, Guid? RenewableLinkId);
