using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Guard an explicit classification-only association; never establish a lot, supplier or origin from a part number.</summary>
internal static class PartOnlyClassification
{
    /// <summary>Require the selected and reviewed part and six-digit HS in the same OCR row, with no competing scope.</summary>
    internal static bool Allows(ProductIdentity identity, ProductReviewedRow row, ProductSourceRef source)
    {
        if (row.Location.Page is null || identity.LotId is not null || identity.SupplierId is not null ||
            row.Claims.Any(claim => claim.Source.Assertion.Field is CandidateFields.ProductId or CandidateFields.LineId
                or CandidateFields.SupplierId or CandidateFields.LotId)) return false;
        var parts = row.Claims.Where(claim => claim.Source.Assertion.Field == CandidateFields.PartId).ToArray();
        var codes = row.Claims.Where(claim => claim.Source.Assertion.Field == CandidateFields.SuggestedHs).ToArray();
        if (parts.Length != 1 || codes.Length != 1 ||
            ProductProofRules.Value(parts[0]) is not { } part || part.Value != identity.PartId ||
            ProductProofRules.Value(codes[0]) is not { } hs ||
            ProductProofRules.Comparable(hs.Field, hs.Value).Length != Policy.ProductHsDigits) return false;
        return source.Assertions.Any(item => item.AssertionId == part.AssertionId) &&
            source.Assertions.Any(item => item.AssertionId == hs.AssertionId);
    }
}
