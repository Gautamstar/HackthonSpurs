namespace HackthonSpurs.Application.Queries;

/// <summary>The revision printed in the selected BOM, not a claim about the latest revision across all uploads.</summary>
public sealed record ValueTrackerRevision(string Revision, string? DrawingId, string? Status, ValueTrackerCitation Source);
