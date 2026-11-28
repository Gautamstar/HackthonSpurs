using System.Security.Cryptography;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Validate one explicit candidate decision and delegate its atomic mutation.</summary>
/// <param name="sources">Server-owned identity and cited evidence resolver.</param>
/// <param name="writer">Durable append-only write port.</param>
public sealed class SaveCandidateReview(ReviewSources sources, ICandidateReviewWriter writer)
{
    /// <summary>Record input for target as the authenticated actorId; cancellation does not make retry unsafe.</summary>
    public async Task<ReviewResult<ReviewDecision>> ExecuteAsync(ReviewTarget target, Guid actorId,
        ReviewDecisionInput input, CancellationToken ct)
    {
        if (!CandidateReviewRules.Valid(input, actorId)) return new(Error: Errors.InvalidReviewRequest);

        var request = JsonSerializer.SerializeToUtf8Bytes(new { actorId, input });
        string fingerprint = Convert.ToHexStringLower(SHA256.HashData(request));
        var replay = await writer.FindOperationAsync(target, input.OperationId, ct);
        if (replay is not null)
            return replay.Fingerprint == fingerprint ? new(replay.Decision) : new(Error: Errors.ReviewOperationConflict);

        var lookup = await sources.FindAsync(target, ct);
        if (lookup.Value is not { } source) return new(Error: lookup.Error);
        var error = CandidateReviewRules.Normalize(source.Assertion, input, out var correctedValue, out var correctedUnit);
        if (error is not null) return new(Error: error);
        return await writer.AppendAsync(new(source, input.OperationId, input.ExpectedVersion, input.Action!,
            correctedValue, correctedUnit, input.Reason, actorId, fingerprint), ct);
    }
}
