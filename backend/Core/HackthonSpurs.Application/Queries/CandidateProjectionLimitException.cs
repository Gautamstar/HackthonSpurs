namespace HackthonSpurs.Application.Queries;

/// <summary>Stop projection without returning a misleading partial set when the evidence exceeds a defined limit.</summary>
internal sealed class CandidateProjectionLimitException : Exception;
