using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Pin only documentary context that actually qualifies the chosen origin, preserving V1 fail-closed compatibility.</summary>
internal static class ProofCaseQualification
{
    /// <summary>Check the presently reviewed physical source has one country and an eligible documentary basis at asOf.</summary>
    internal static bool Ready(ProductReviewedRow row, DateTimeOffset asOf)
    {
        var today = DateOnly.FromDateTime(asOf.UtcDateTime);
        return OriginValues(row) is [var origin, ..] &&
            ProductSourceQualifications.Restriction(origin.Field, ProductSourceQualifications.Metadata(row), today) is null;
    }

    /// <summary>Require selected origins and exact qualification support, and refuse redundant detached approval pins.</summary>
    internal static bool Allows(ProductReviewedRow full, ProductReviewedRow selected, DateTimeOffset asOf)
    {
        var origins = OriginValues(full);
        if (origins.Length == 0 || !Ready(full, asOf) || !ProductWorkbookValidity.IncludesReviewedStart(full, selected))
            return false;
        var country = origins[0].Value;
        var today = DateOnly.FromDateTime(asOf.UtcDateTime);
        var chosen = OriginValues(selected).FirstOrDefault(value => value.Value == country);
        if (chosen is null || !Qualifies(selected, chosen.Field, today) ||
            selected.Metadata.Any(claim => claim.Head is { } head && head.DecidedAt >= asOf)) return false;

        // V1 independently reads detached header authority only from approvals preceding the authorization. A change
        // to each selected detached qualifier must therefore remove that same prior authority on the rollback binary.
        for (int i = 0; i < selected.Metadata.Count; i++)
        {
            if (selected.Metadata[i].Head is null) continue;
            var removed = full.Metadata.Select(claim => claim.Source.Target == selected.Metadata[i].Source.Target
                ? claim with { Head = null } : claim).ToArray();
            if (Qualifies(full with { Metadata = removed }, chosen.Field, today)) return false;
        }
        return true;
    }

    /// <summary>Keep reviewed physical origin claims only if they all name one country.</summary>
    private static ProductValue[] OriginValues(ProductReviewedRow row)
    {
        var values = row.Claims.Select(ProductProofRules.Value).OfType<ProductValue>()
            .Where(value => value.Field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin).ToArray();
        return values.Select(value => value.Value).Distinct(StringComparer.Ordinal).Take(2).Count() == 1 ? values : [];
    }

    /// <summary>Apply the same qualified basis to a pinned or masked row at the fixed UTC date.</summary>
    private static bool Qualifies(ProductReviewedRow row, string field, DateOnly today) =>
        ProductSourceQualifications.Restriction(field, ProductSourceQualifications.Metadata(row), today) is null;
}
