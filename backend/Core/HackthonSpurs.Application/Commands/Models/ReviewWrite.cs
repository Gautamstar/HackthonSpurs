using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>A validated write against an exact source, with a canonical correction and authenticated actor.</summary>
public sealed record ReviewWrite(ReviewSource Source, Guid OperationId, int ExpectedVersion, string Action,
    string? CorrectedValue, string? CorrectedUnit, string? Reason, Guid ActorId, string Fingerprint);
