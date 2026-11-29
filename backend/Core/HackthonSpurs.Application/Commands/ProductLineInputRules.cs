using System.Text.RegularExpressions;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Check bounded, exact human inputs before reading or locking any proof ledger.</summary>
internal static class ProductLineInputRules
{
    private static readonly Regex Amount = CandidateLabels.Whole(ReviewLexicon.InvariantAmount);

    /// <summary>Validate the common operation envelope including required reason and authenticated actor.</summary>
    internal static bool Envelope(Guid operationId, Guid actorId, string? reason) =>
        operationId != Guid.Empty && actorId != Guid.Empty && Safe(reason, Policy.MaxReviewReason);

    /// <summary>Validate the exact bounded assertion references needed to pin an observed physical source row.</summary>
    internal static bool Reference(ProductSourceRef? source) => source is { DocumentId: var id, Assertions: { } assertions } &&
        id != Guid.Empty && assertions.Count is > 0 and <= Policy.MaxProductAssertionRefs &&
        assertions.All(item => item is { Version: > 0 } && Digest(item.AssertionId)) &&
        assertions.Select(item => item.AssertionId).Distinct(StringComparer.Ordinal).Count() == assertions.Count;

    /// <summary>Check the wire value used for receipt assertion IDs and comparison revisions.</summary>
    internal static bool Digest(string? value) => value is { Length: Policy.ReviewDigestLength } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Normalize an explicitly authorized product identity without inventing optional keys.</summary>
    internal static ProductIdentity? Identity(ProductIdentity identity) =>
        IdentityKey(identity.ProductId) && IdentityKey(identity.LineId) && IdentityKey(identity.PartId) &&
        (identity.LotId is null || IdentityKey(identity.LotId)) &&
        (identity.SupplierId is null || IdentityKey(identity.SupplierId))
            ? new(identity.ProductId.Trim(), identity.LineId.Trim(), identity.PartId.Trim(),
                identity.LotId?.Trim(), identity.SupplierId?.Trim()) : null;

    /// <summary>Validate and normalize manual values; clients cannot attach fabricated receipts or versions.</summary>
    internal static IReadOnlyList<ProductValue>? ManualValues(IReadOnlyList<ProductValue>? candidates)
    {
        if (candidates is null) return [];
        if (candidates.Count > Policy.MaxProductBaselineValues) return null;
        List<ProductValue> result = [];
        foreach (var item in candidates)
        {
            if (item is null || !ProductProofRules.IsValueField(item.Field) || !Safe(item.Value, Policy.MaxCandidateValue) ||
                item.Source is not null || item.AssertionId is not null || item.Version is not null ||
                result.Any(value => value.Field == item.Field)) return null;
            var measured = CandidateValues.UnitField(item.Field) is not null;
            if (measured && (!Safe(item.Unit, Policy.MaxReviewUnit) || !Amount.IsMatch(item.Value.Trim())) ||
                !measured && item.Unit is not null) return null;
            var normalized = CandidateValues.Create(item.Field, item.Value, [], item.Unit is { } unit ? [unit] : [], measured);
            if (normalized.NormalizedValue is null) return null;
            result.Add(new(item.Field, normalized.NormalizedValue, normalized.Unit));
        }
        return result;
    }

    /// <summary>Require an exact supported action and a source assertion exclusively for source selection.</summary>
    internal static bool Reliance(ProductRelianceInput input, Guid actorId) =>
        Envelope(input.OperationId, actorId, input.Reason) && ProductProofRules.Fields.Contains(input.Field) &&
        Digest(input.Revision) && input.ExpectedVersion is >= 0 and < int.MaxValue &&
        (input.Action switch
        {
            ProductWire.RelyOnSource => Digest(input.AssertionId),
            ProductWire.KeepBaseline or ProductWire.Unresolved => input.AssertionId is null,
            _ => false
        });

    /// <summary>Require a bounded single-line source identity without synthesizing placeholders.</summary>
    private static bool IdentityKey(string? value) => Safe(value, Policy.MaxCandidateValue) && CandidateValues.IsIdentity(value!);

    /// <summary>Reject blank, unbounded or control-bearing user text before JSON or database persistence.</summary>
    private static bool Safe(string? value, int limit) => value is { Length: > 0 } && value.Length <= limit &&
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
