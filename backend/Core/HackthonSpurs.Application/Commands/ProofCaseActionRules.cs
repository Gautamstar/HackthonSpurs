using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Validate one unambiguous action envelope before accessing protected state.</summary>
internal static class ProofCaseActionRules
{
    /// <summary>Require target/source exact selectors and fields specific to input's single intent.</summary>
    internal static bool Valid(ProofCaseSelector target, ProofCaseSelector? source, ProofCaseActionInput input, Guid actor)
    {
        if (!ProofCaseQueries.Valid(target) || source is not null && !ProofCaseQueries.Valid(source) ||
            !ProductLineInputRules.Envelope(input.OperationId, actor, input.Reason) ||
            !ProductLineInputRules.Digest(input.CaseId) || !ProductLineInputRules.Digest(input.ExpectedDigest))
            return false;
        bool onlyReviewRefs = input.Field is null && input.Revision is null && input.ExpectedVersion is null &&
            input.Decision is null && input.AssertionId is null;
        return input.Action switch
        {
            ProofCaseWire.Establish => onlyReviewRefs && input.LinkId is null && input.LegacyLineId != Guid.Empty
                && References(target, input),
            ProofCaseWire.Link => source is not null && onlyReviewRefs && input.LegacyLineId is null && input.LinkId is null
                && References(source, input),
            ProofCaseWire.Renew => source is not null && onlyReviewRefs && input.LegacyLineId is null
                && input.LinkId is { } link && link != Guid.Empty && References(source, input),
            ProofCaseWire.Rely => input.LegacyLineId is null && input.Assertions is null && input.ExpectedVersion is { } expected &&
                (input.Decision != ProductWire.RelyOnSource ? input.LinkId is null : input.LinkId is { } chosen && chosen != Guid.Empty) &&
                ProductLineInputRules.Reliance(new(input.OperationId, input.Field!, input.Revision!, expected,
                    input.Decision!, input.Reason, input.AssertionId), actor),
            _ => false
        };
    }

    /// <summary>Verify the bounded unique positive-version assertions addressed to selector's exact receipt.</summary>
    private static bool References(ProofCaseSelector selector, ProofCaseActionInput input) =>
        ProductLineInputRules.Reference(new(selector.DocumentId, input.Assertions!));
}
