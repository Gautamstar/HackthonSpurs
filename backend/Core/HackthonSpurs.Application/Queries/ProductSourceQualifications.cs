using System.Globalization;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Qualify located and reviewed documentary evidence separately from a product assertion.</summary>
internal static class ProductSourceQualifications
{
    /// <summary>Read approved row/header metadata without borrowing values from another scope in the receipt.</summary>
    internal static ProductSourceMetadata Metadata(ProductReviewedRow row)
    {
        var claims = row.Claims.Concat(row.Metadata).Where(item => CandidateMetadata.IsMetadata(item.Source.Assertion.Field))
            .ToLookup(item => item.Source.Assertion.Field);
        bool conflict = false;
        // Retain competing known values even when their reviews are incomplete.
        string? Read(string field)
        {
            var known = claims[field].Select(item => ProductProofRules.Value(item)?.Value ?? item.Source.Assertion.NormalizedValue)
                .OfType<string>().Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (known.Length > 1)
            {
                conflict = true;
                return null;
            }
            return claims[field].Select(ProductProofRules.Value).OfType<ProductValue>().FirstOrDefault()?.Value;
        }

        var type = Read(CandidateFields.DocumentType);
        var date = Read(CandidateFields.DocumentDate);
        var start = Read(CandidateFields.ValidFrom);
        var end = Read(CandidateFields.ValidTo);
        var workbook = ProductWorkbookValidity.Read(row, type, start, end);
        conflict |= workbook.Conflict;
        conflict |= Date(date, out var issued) && Date(end, out var to) && issued > to;
        var types = claims[CandidateFields.DocumentType];
        bool certificateObservation = types.Any(item => CandidateMetadata.IsCertificateObservation(item.Source.Assertion));
        bool approvedCertificate = types.Any(item => ProductProofRules.Value(item)?.Value == ProductWire.OriginCertificate);
        bool explicitOtherType = types.Any(item => item.Source.Assertion.NormalizedValue is not null &&
            !CandidateMetadata.IsCertificateObservation(item.Source.Assertion));
        if (!certificateObservation && !approvedCertificate && !row.CertificateScopeUnconfirmed &&
            !(row.ReceiptHasCertificate && !explicitOtherType))
            return WithWorkbook(new(type, date, end, conflict, start));

        var proof = types.Concat(claims[CandidateFields.ValidFrom]).Concat(claims[CandidateFields.ValidTo])
            .Select(ProductProofRules.Value).OfType<ProductValue>().ToArray();
        var restriction = CertificateBasis(row.CertificateScopeUnconfirmed, conflict, types, claims[CandidateFields.ValidFrom],
            claims[CandidateFields.ValidTo], start, end);
        return WithWorkbook(new(type, date, end, conflict, start, restriction, proof));

        // The original start can only remove eligibility; it is never a reviewed metadata value.
        ProductSourceMetadata WithWorkbook(ProductSourceMetadata metadata) =>
            metadata with { ObservedWorkbookStart = workbook.Start, WorkbookStartRestriction = workbook.ReviewRestriction };
    }

    /// <summary>Keep the recorded link separate from an eligible current start and a reviewed metadata value.</summary>
    internal static ProductSourceMetadata ForLink(ProductReviewedRow row, ProductLink link)
    {
        var metadata = Metadata(row);
        return metadata with { WorkbookStartRestriction = metadata.WorkbookStartRestriction ??
            ProductWorkbookValidity.LinkRestriction(metadata, link, row) };
    }

    /// <summary>Resolve original-scope certainty and require a complete, consistent set of current reviewed certificate dates.</summary>
    private static string? CertificateBasis(bool scopeUnconfirmed, bool conflict, IEnumerable<ProductReviewedClaim> types,
        IEnumerable<ProductReviewedClaim> starts, IEnumerable<ProductReviewedClaim> ends, string? from, string? to)
    {
        if (scopeUnconfirmed) return ProductWire.SourceScopeConflict;
        if (conflict) return ProductWire.MetadataConflict;
        if (!ReviewedAs(types, ProductWire.OriginCertificate)) return ProductWire.OriginTypeUnconfirmed;
        if (starts.Concat(ends).Any(item => item.Source.Assertion.NormalizedValue is null))
            return ProductWire.MetadataConflict;
        if (!ReviewedAs(starts, from) || !ReviewedAs(ends, to)) return ProductWire.OriginValidityUnconfirmed;
        return Date(from, out var start) && Date(to, out var end) && start <= end ? null : ProductWire.MetadataConflict;
    }

    /// <summary>Require each independently extracted occurrence of a required field to support the same reviewed value.</summary>
    private static bool ReviewedAs(IEnumerable<ProductReviewedClaim> claims, string? expected) => expected is not null &&
        claims.Any() && claims.All(item => ProductProofRules.Value(item)?.Value == expected);

    /// <summary>Project attributable certificate proof at today only when the source row remains actively linked.</summary>
    internal static ProductCertificateProof? Certificate(ProductSourceMetadata metadata, DateOnly today, bool active)
    {
        if (metadata.CertificateProofs is not { } proofs) return null;
        var restriction = !active ? ProductWire.SourceScopeConflict : CertificateRestriction(metadata, today);
        return new(restriction is null, restriction, proofs);
    }

    /// <summary>Restrict reliance on the field at today without granting a product link or inventing an origin.</summary>
    internal static string? Restriction(string field, ProductSourceMetadata metadata, DateOnly today)
    {
        if (metadata.CertificateProofs is not null)
            return CertificateRestriction(metadata, today);
        if (metadata.Conflict) return ProductWire.MetadataConflict;
        var validity = DateRestriction(metadata, today);
        if (validity is not null || field == CandidateFields.SuggestedHs) return validity;
        if (metadata.DocumentType != ProductWire.SupplierDeclaration) return ProductWire.OriginTypeUnconfirmed;
        return Date(metadata.ValidTo, out _) ? null : ProductWire.OriginValidityUnconfirmed;
    }

    /// <summary>Prefer a known date incompatibility over incomplete reviews, but never over conflicting scope or metadata.</summary>
    private static string? CertificateRestriction(ProductSourceMetadata metadata, DateOnly today) =>
        metadata.CertificateRestriction is ProductWire.SourceScopeConflict or ProductWire.MetadataConflict
            ? metadata.CertificateRestriction
            : DateRestriction(metadata, today) ?? metadata.CertificateRestriction;

    /// <summary>Evaluate the inclusive interval on the UTC date and reject a document issued in the future.</summary>
    private static string? DateRestriction(ProductSourceMetadata metadata, DateOnly today)
    {
        if ((Date(metadata.DocumentDate, out var issued) && issued > today) ||
            (Date(metadata.ValidFrom, out var from) && from > today) ||
            metadata.ObservedWorkbookStart is { } observed && observed > today) return ProductWire.SourceNotCurrent;
        return Date(metadata.ValidTo, out var end) && end < today ? ProductWire.SourceExpired : metadata.WorkbookStartRestriction;
    }

    /// <summary>Parse an explicitly reviewed ISO date, never a document name, upload timestamp or issue-date substitute.</summary>
    private static bool Date(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, ProductWire.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
