using System.Globalization;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Evaluate explicit reviewed product keys, comparable values and independent source qualifications.</summary>
internal static class ProductProofRules
{
    internal static readonly string[] Fields = [CandidateFields.SuggestedHs,
        CandidateFields.ManufacturingOrigin, CandidateFields.DeclaredOrigin];

    private static readonly string[] IdentityFields = [CandidateFields.ProductId, CandidateFields.LineId,
        CandidateFields.PartId, CandidateFields.LotId, CandidateFields.SupplierId];

    /// <summary>Distinguish append-only human decisions that promote an actual normalized original.</summary>
    internal static bool Approved(ReviewDecision? decision) =>
        decision?.Action is ReviewLexicon.Accept or ReviewLexicon.Correct;

    /// <summary>Identify explicit document-level qualifications, not a product value.</summary>
    internal static bool IsMetadata(string field) => field is CandidateFields.DocumentType or
        CandidateFields.DocumentDate or CandidateFields.ValidTo;

    /// <summary>Identify a controlled BOM field authorized for a manual or workbook baseline.</summary>
    internal static bool IsValueField(string field) => Fields.Contains(field) || field is CandidateFields.Quantity or
        CandidateFields.NetMass or CandidateFields.UnitCost or CandidateFields.ExtendedCost or CandidateFields.DeclaredValue
        or CandidateFields.Supplier;

    /// <summary>Read the latest approved value of claim, retaining the source literal and exact reviewed version.</summary>
    internal static ProductValue? Value(ProductReviewedClaim claim)
    {
        var assertion = claim.Source.Assertion;
        if (!Approved(claim.Head) || assertion.Status != CandidateLexicon.Candidate ||
            assertion.NormalizedValue is null || assertion.Evidence.Count == 0) return null;
        var value = claim.Head!.Action == ReviewLexicon.Correct ? claim.Head.CorrectedValue : assertion.NormalizedValue;
        var unit = claim.Head.Action == ReviewLexicon.Correct ? claim.Head.CorrectedUnit : assertion.Unit;
        return value is null ? null : new(assertion.Field, value, unit, claim.Source.Target.AssertionId, claim.Head.Version, assertion);
    }

    /// <summary>Resolve one complete workbook identity only when all known keys were reviewed and no key is ambiguous.</summary>
    internal static ProductIdentity? WorkbookIdentity(ProductReviewedRow row)
    {
        var keys = Keys(row);
        if (keys.Values.Any(key => key.Known.Length > 1 ||
            key.Known.Length == 1 && !key.Approved.Contains(key.Known[0]))) return null;
        string? Key(string field) => keys[field].Approved.SingleOrDefault();
        return Key(CandidateFields.ProductId) is { } product && Key(CandidateFields.LineId) is { } line &&
            Key(CandidateFields.PartId) is { } part
            ? new(product, line, part, Key(CandidateFields.LotId), Key(CandidateFields.SupplierId)) : null;
    }

    /// <summary>Require either complete identity tuple and refuse all conflicts in the full physical row.</summary>
    internal static bool Links(ProductIdentity identity, ProductReviewedRow row)
    {
        var keys = Keys(row);
        var expected = new[] { identity.ProductId, identity.LineId, identity.PartId, identity.LotId, identity.SupplierId };
        bool[] confirmed = new bool[expected.Length];
        for (int i = 0; i < expected.Length; i++)
        {
            var seen = keys[IdentityFields[i]];
            if (seen.Known.Length > 1 ||
                (expected[i] is { } value && seen.Known.Any(key => key != value))) return false;
            confirmed[i] = expected[i] is { } match && seen.Approved.Contains(match);
        }
        return confirmed[2] && ((confirmed[0] && confirmed[1]) || (confirmed[3] && confirmed[4]));
    }

    /// <summary>Pin the reviewed identity claims that the actor actually saw rather than authorizing a changed unseen identity.</summary>
    internal static bool CoversIdentity(ProductIdentity identity, ProductReviewedRow row, ProductSourceRef reference, bool workbook)
    {
        var submitted = reference.Assertions.Select(item => item.AssertionId).ToHashSet(StringComparer.Ordinal);
        var values = row.Claims.Where(claim => submitted.Contains(claim.Source.Target.AssertionId))
            .Select(Value).OfType<ProductValue>().ToLookup(item => item.Field, item => item.Value);
        bool Has(string field, string? expected) => expected is not null && values[field].Contains(expected);
        var productLine = Has(CandidateFields.ProductId, identity.ProductId) && Has(CandidateFields.LineId, identity.LineId);
        var lot = Has(CandidateFields.LotId, identity.LotId);
        var supplier = Has(CandidateFields.SupplierId, identity.SupplierId);
        return Has(CandidateFields.PartId, identity.PartId) && (workbook
            ? productLine && (identity.LotId is null || lot) && (identity.SupplierId is null || supplier)
            : productLine || lot && supplier);
    }

    /// <summary>Refuse a common basis when compatible links name conflicting lots or suppliers outside the baseline's known scope.</summary>
    internal static bool HasScopeConflict(ProductIdentity identity, IEnumerable<ProductReviewedRow> rows)
    {
        if (identity.LotId is not null && identity.SupplierId is not null) return false;
        var scopes = rows.Select(Keys).ToArray();
        return identity.LotId is null &&
            scopes.SelectMany(keys => keys[CandidateFields.LotId].Known).Distinct(StringComparer.Ordinal).Take(2).Count() > 1 ||
            identity.SupplierId is null &&
            scopes.SelectMany(keys => keys[CandidateFields.SupplierId].Known).Distinct(StringComparer.Ordinal).Take(2).Count() > 1;
    }

    /// <summary>Preserve every reviewed identity proof actually used to admit the original physical linkage.</summary>
    internal static ProductSourceRef WithIdentityEvidence(ProductSourceRef submitted, ProductReviewedRow row) => submitted with
    {
        Assertions = submitted.Assertions.Concat(row.Claims
            .Where(claim => IdentityFields.Contains(claim.Source.Assertion.Field))
            .Select(Value).OfType<ProductValue>()
            .Select(value => new ProductAssertionRef(value.AssertionId!, value.Version!.Value)))
            .DistinctBy(item => item.AssertionId, StringComparer.Ordinal).ToArray()
    };

    /// <summary>Read reviewed qualifications inside the row or at explicitly document-wide scope.</summary>
    internal static ProductSourceMetadata Metadata(ProductReviewedRow row)
    {
        var claims = row.Claims.Concat(row.Metadata).Where(item => IsMetadata(item.Source.Assertion.Field))
            .ToLookup(item => item.Source.Assertion.Field);
        bool conflict = false;
        string? Read(string field)
        {
            var known = claims[field].Select(item => Value(item)?.Value ?? item.Source.Assertion.NormalizedValue)
                .OfType<string>().Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (known.Length > 1)
            {
                conflict = true;
                return null;
            }
            return claims[field].Select(Value).OfType<ProductValue>().FirstOrDefault()?.Value;
        }
        var type = Read(CandidateFields.DocumentType);
        var date = Read(CandidateFields.DocumentDate);
        var end = Read(CandidateFields.ValidTo);
        conflict |= Date(date, out var from) && Date(end, out var to) && from > to;
        return new(type, date, end, conflict);
    }

    /// <summary>Return a stable indication of why field cannot rely on this source on the UTC date today.</summary>
    internal static string? Restriction(string field, ProductSourceMetadata metadata, DateOnly today)
    {
        if (metadata.Conflict) return ProductWire.MetadataConflict;
        if (Date(metadata.DocumentDate, out var issued) && issued > today) return ProductWire.SourceNotCurrent;
        bool dated = Date(metadata.ValidTo, out var end);
        if (dated && end < today) return ProductWire.SourceExpired;
        if (field == CandidateFields.SuggestedHs) return null;
        if (metadata.DocumentType is not (ProductWire.OriginCertificate or ProductWire.SupplierDeclaration))
            return ProductWire.OriginTypeUnconfirmed;
        return dated ? null : ProductWire.OriginValidityUnconfirmed;
    }

    /// <summary>Parse an explicitly reviewed ISO date from candidate metadata, not a document name or upload timestamp.</summary>
    private static bool Date(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, ProductWire.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>Compare values on exactly one field basis; HS punctuation does not invent a discrepancy.</summary>
    internal static string Comparable(string field, string value) => field == CandidateFields.SuggestedHs
        ? new(value.Where(char.IsAsciiDigit).ToArray()) : value;

    /// <summary>Retain competing known keys even when the caller did not select their assertion IDs.</summary>
    private static Dictionary<string, (string[] Known, string[] Approved)> Keys(ProductReviewedRow row) => IdentityFields.ToDictionary(
        field => field, field =>
        {
            var claims = row.Claims.Where(item => item.Source.Assertion.Field == field).ToArray();
            var known = claims.Select(item => Value(item)?.Value ?? item.Source.Assertion.NormalizedValue)
                .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            var approved = claims.Select(Value).OfType<ProductValue>().Select(item => item.Value)
                .Distinct(StringComparer.Ordinal).ToArray();
            return (known, approved);
        }, StringComparer.Ordinal);
}
