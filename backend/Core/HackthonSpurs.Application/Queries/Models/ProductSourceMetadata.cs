namespace HackthonSpurs.Application.Queries;

/// <summary>Only safe independently reviewed source qualifications; absent metadata is not inferred.</summary>
internal sealed record ProductSourceMetadata(string? DocumentType, string? DocumentDate, string? ValidTo, bool Conflict);
