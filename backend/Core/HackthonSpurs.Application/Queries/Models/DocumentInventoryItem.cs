namespace HackthonSpurs.Application.Queries;

/// <summary>Workspace-visible submission metadata without originals, transcripts, or review decisions.</summary>
public sealed record DocumentInventoryItem(Guid Id, string State, string MediaType, DateTimeOffset CreatedAt, bool SendToOcr);
