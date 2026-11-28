using HackthonSpurs.Application.Commands;

namespace HackthonSpurs.Api.Contracts;

/// <summary>Strict review body; actor and cited evidence can only be supplied by the server.</summary>
internal sealed record CandidateReviewRequest(Guid OperationId, int? ExpectedVersion, string? Action,
    string? CorrectedValue, string? CorrectedUnit, string? Reason)
{
    /// <summary>Validate that expectedVersion was sent explicitly and extract the application fields.</summary>
    internal ReviewDecisionInput? ToInput() => ExpectedVersion is { } version
        ? new(OperationId, version, Action, CorrectedValue, CorrectedUnit, Reason)
        : null;
}
