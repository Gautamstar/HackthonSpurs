using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Explicit, origin-only association for one reviewed blanket certificate goods row, never a part-only or address match.</summary>
internal static class BlanketSupplierLink
{
    /// <summary>Require the selected BOM's original supplier and part, eligible dated issuer proof, and pinned approved certificate heads.</summary>
    internal static bool Allows(ProductLine line, ProductReviewedRow? baseline, ProductReviewedRow row, ProductSourceRef selection, DateOnly today, bool pinVersions = true)
    {
        if (line.Source is null || baseline is null || baseline.Location.Sheet is null || line.Identity.LotId is not null || line.Identity.SupplierId is not null ||
            row.Location.Page != 1) return false;
        var expected = One(baseline, CandidateFields.Supplier);
        var issuer = One(row, CandidateFields.Supplier);
        var part = One(row, CandidateFields.PartId);
        var country = One(row, CandidateFields.DeclaredOrigin);
        var type = One(row, CandidateFields.DocumentType);
        var from = One(row, CandidateFields.ValidFrom);
        var to = One(row, CandidateFields.ValidTo);
        if (expected?.Source is null || issuer?.Source is null || type?.Source is null || part?.Source is null ||
            country?.Source is null || from is null || to is null || row.Claims.Any(c =>
                c.Source.Assertion.Field is CandidateFields.LotId or CandidateFields.ProductId or CandidateFields.LineId or CandidateFields.SupplierId)) return false;
        if (type.Source.Evidence.FirstOrDefault()?.Excerpt != CandidateLexicon.BlanketDesignation ||
            !issuer.Source.Evidence.Any(e => row.Location.Geometry == true ? e.Excerpt == CandidateLexicon.BlanketRole :
                issuer.Source.RowContext is { Geometry: false } && type.Source.RowContext == issuer.Source.RowContext &&
                BlanketTablePreamble.IsRolePair(e.Excerpt)) ||
            type.Value != ProductWire.OriginCertificate || ProductSourceQualifications.Certificate(ProductSourceQualifications.Metadata(row), today, true)
                is not { EligibleForReliance: true }) return false;
        // A review can reconcile a printed supplier short name with its legal name, never substitute an unrelated issuer or part.
        if (!Same(expected.Value, expected.Source.RawValue) || !Same(expected.Value, issuer.Value) ||
            !(Same(expected.Value, issuer.Source.RawValue) || expected.Value.Length >= 4 &&
              issuer.Source.RawValue.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(word => Same(word.Trim(',', '.', ';'), expected.Value))) ||
            !Same(part.Value, line.Identity.PartId) || !Same(part.Value, part.Source.RawValue) ||
            country.Value != country.Source.NormalizedValue || from.Value != from.Source?.NormalizedValue || to.Value != to.Source?.NormalizedValue)
            return false;
        return new[] { issuer, part, country, type, from, to }.All(v =>
            selection.Assertions.Any(a => a.AssertionId == v.AssertionId && (!pinVersions || a.Version == v.Version)));
    }

    /// <summary>Return one currently approved field; ambiguous duplicate source observations cannot become proof.</summary>
    private static ProductValue? One(ProductReviewedRow row, string field)
    {
        var found = row.Claims.Where(c => c.Source.Assertion.Field == field).Take(2).ToArray();
        return found.Length == 1 ? ProductProofRules.Value(found[0]) : null;
    }

    /// <summary>Compare identifiers or issuer names without fuzzy spelling, transliteration or address inference.</summary>
    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
