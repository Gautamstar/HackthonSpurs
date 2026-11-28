namespace HackthonSpurs.Application.Queries;

/// <summary>A receipt ordering key recording the exact timestamp and ID at a page boundary.</summary>
public sealed record DocumentInventoryCursor(DateTimeOffset CreatedAt, Guid Id);
