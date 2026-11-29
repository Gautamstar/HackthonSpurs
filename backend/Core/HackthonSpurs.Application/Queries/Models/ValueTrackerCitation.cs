namespace HackthonSpurs.Application.Queries;

/// <summary>Exact supporting native cell addresses in the selected receipt and its named worksheet.</summary>
public sealed record ValueTrackerCitation(Guid DocumentId, string Sheet, IReadOnlyList<string> Cells);
