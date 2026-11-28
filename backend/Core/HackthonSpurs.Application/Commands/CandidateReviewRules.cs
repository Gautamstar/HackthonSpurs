using System.Text.RegularExpressions;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Validate a human decision without inventing a missing or conflicting original assertion.</summary>
internal static class CandidateReviewRules
{
    private static readonly Regex Amount = CandidateLabels.Whole(ReviewLexicon.InvariantAmount);

    /// <summary>Validate the operation envelope before querying the source or the decision ledger.</summary>
    internal static bool Valid(ReviewDecisionInput input, Guid actorId) =>
        input.OperationId != Guid.Empty && input.ExpectedVersion is >= 0 and < int.MaxValue && actorId != Guid.Empty &&
        input.Action is ReviewLexicon.Accept or ReviewLexicon.Correct or ReviewLexicon.Reject or ReviewLexicon.Unresolved &&
        SafeText(input.CorrectedValue, Policy.MaxCandidateValue) && SafeText(input.CorrectedUnit, Policy.MaxReviewUnit) &&
        SafeText(input.Reason, Policy.MaxReviewReason) &&
        (input.Action == ReviewLexicon.Correct ? input.CorrectedValue is not null && input.Reason is not null
            : input.CorrectedValue is null && input.CorrectedUnit is null);

    /// <summary>Check source eligibility and produce the normalized optional correction, preserving the literal citation.</summary>
    internal static BackendError? Normalize(CandidateAssertion source, ReviewDecisionInput input,
        out string? correctedValue, out string? correctedUnit)
    {
        correctedValue = correctedUnit = null;
        if (input.Action is ReviewLexicon.Reject or ReviewLexicon.Unresolved) return null;
        if (source.Status != CandidateLexicon.Candidate || source.NormalizedValue is null || source.Evidence.Count == 0)
            return Errors.ReviewSourceUnresolved;
        if (input.Action != ReviewLexicon.Correct) return null;

        bool measured = CandidateValues.UnitField(source.Field) is not null;
        if (measured ? input.CorrectedUnit is null || !Amount.IsMatch(input.CorrectedValue!.Trim()) : input.CorrectedUnit is not null)
            return Errors.InvalidReviewRequest;
        var corrected = CandidateValues.Create(source.Field, input.CorrectedValue!, source.Evidence,
            input.CorrectedUnit is { } unit ? [unit] : [], nativeNumber: measured);
        correctedValue = corrected.NormalizedValue;
        correctedUnit = corrected.Unit;
        return correctedValue is not null ? null : Errors.InvalidReviewRequest;
    }

    /// <summary>Permit only nonempty bounded single-line text; in particular PostgreSQL cannot store an embedded null.</summary>
    private static bool SafeText(string? value, int limit) =>
        value is null || value.Length <= limit && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
