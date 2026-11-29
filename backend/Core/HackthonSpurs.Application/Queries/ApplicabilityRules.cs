using System.Globalization;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Explain exact observed identity checks without changing records or promoting proposals to proof.</summary>
internal static class ApplicabilityRules
{
    private static readonly string[] IdentityFields =
    [
        CandidateFields.PartId, CandidateFields.ProductId, CandidateFields.LineId, CandidateFields.LotId,
        CandidateFields.SupplierId, TrackerWire.Revision
    ];

    /// <summary>Choose only unique undisputed normalized identity assertions from row.</summary>
    internal static ApplicabilityIdentity Identity(ApplicabilityRow row) => new(
        Field(row, CandidateFields.PartId)?.Normalized, Field(row, CandidateFields.ProductId)?.Normalized,
        Field(row, CandidateFields.LineId)?.Normalized, Field(row, CandidateFields.LotId)?.Normalized,
        Field(row, CandidateFields.SupplierId)?.Normalized, Field(row, TrackerWire.Revision)?.Normalized);

    /// <summary>Retain the exact observed BOM scope on row if its printed product and revision are both attributable.</summary>
    internal static ApplicabilityReference Reference(ApplicabilityRow row)
    {
        var reference = row.Reference;
        if (reference.Kind != ObservationWire.Material ||
            reference.Locator.Kind != Wire.Cells || row.ScopeKey is null ||
            row.ScopeKey != reference.Locator.Sheet ||
            Identity(row) is not { Product: { } product, Revision: { } revision }) return reference;
        return reference with { TrackerScope = new(reference.DocumentId, product, revision) };
    }

    /// <summary>Require a part key and at least one independently observed pair before searching candidates by keys.</summary>
    internal static bool CanLookUp(ApplicabilityIdentity keys) => keys.Part is not null &&
        (keys.Product is not null && keys.Line is not null || keys.Lot is not null && keys.Supplier is not null);

    /// <summary>Compare source and target within their immutable rows on today's UTC applicability date.</summary>
    internal static ApplicabilitySuggestion? Suggest(ApplicabilityRow source, ApplicabilityRow target, DateOnly today)
    {
        var left = Identity(source);
        var right = Identity(target);
        bool productAligned = Equal(left.Product, right.Product) && Equal(left.Line, right.Line);
        bool lotAligned = Equal(left.Lot, right.Lot) && Equal(left.Supplier, right.Supplier);
        if (!Equal(left.Part, right.Part) || !productAligned && !lotAligned) return null;

        var targetReference = Reference(target);
        var input = source.Reference.Kind == ObservationWire.Material ? source : target;
        var declaration = source.Reference.Kind == ObservationWire.Declaration ? source : target;
        List<string> issues = [];
        if (Different(left.Product, right.Product) || Different(left.Line, right.Line)) issues.Add(ApplicabilityWire.IdentityMismatch);
        if (Different(left.Lot, right.Lot)) issues.Add(ApplicabilityWire.LotMismatch);
        if (Different(left.Supplier, right.Supplier)) issues.Add(ApplicabilityWire.SupplierMismatch);
        if (Different(left.Revision, right.Revision)) issues.Add(ApplicabilityWire.RevisionMismatch);
        if (IdentityFields.Any(field => Unclear(source, field) || Unclear(target, field)))
            issues.Add(ApplicabilityWire.IdentityUncertain);
        if (Reference(input).TrackerScope is null || (!lotAligned && Identity(declaration).Revision is null))
            issues.Add(ApplicabilityWire.ScopeUnconfirmed);
        var type = Field(declaration, CandidateFields.DocumentType)?.Normalized;
        if (type is not (ProductWire.OriginCertificate or ProductWire.SupplierDeclaration))
            issues.Add(ApplicabilityWire.ScopeUnconfirmed);
        bool sameScope = issues.Count == 0 && input.Reference.Kind == ObservationWire.Material &&
            declaration.Reference.Kind == ObservationWire.Declaration;
        var origins = declaration.Fields.Where(field => field.Field is CandidateFields.DeclaredOrigin or
            CandidateFields.ManufacturingOrigin).ToArray();
        if (origins.Any(field => field.Status == CandidateLexicon.Conflict) ||
            origins.Select(field => field.Normalized).OfType<string>().Distinct(StringComparer.Ordinal).Skip(1).Any())
            issues.Add(ApplicabilityWire.OriginConflict);
        else if (!origins.Any(field => field is { Status: CandidateLexicon.Candidate, Normalized: not null }) ||
            origins.Any(field => field.Status == CandidateLexicon.Unresolved))
            issues.Add(ApplicabilityWire.OriginUnconfirmed);

        var start = Date(declaration, CandidateFields.ValidFrom);
        var end = Date(declaration, CandidateFields.ValidTo);
        var issued = Date(declaration, CandidateFields.DocumentDate);
        if (Unclear(declaration, CandidateFields.ValidFrom) || start > end || issued > end)
            issues.Add(ApplicabilityWire.DateUnconfirmed);
        else if (end < today) issues.Add(ApplicabilityWire.Expired);
        else if (start > today) issues.Add(ApplicabilityWire.NotCurrent);
        else if (end is null || type == ProductWire.OriginCertificate && start is null)
            issues.Add(ApplicabilityWire.DateUnconfirmed);

        var checks = IdentityFields.Select(field => Check(source, target, field)).OfType<ApplicabilityCheck>().ToList();
        if (sameScope && DeclaredOriginCheck(source, target) is { } paired)
        {
            checks.Add(paired);
            if (!paired.Equal) issues.Add(ApplicabilityWire.OriginConflict);
        }

        var state = issues.Count == 0 ? ApplicabilityWire.Candidate : ApplicabilityWire.Restricted;
        issues.Add(ApplicabilityWire.NotConfirmed);
        return new(targetReference, state, checks, issues.Distinct(StringComparer.Ordinal).ToArray());
    }

    /// <summary>Verify a nonempty normalized value presented as a single independently located candidate.</summary>
    private static ObservationField? Field(ApplicabilityRow row, string field) => row.Fields
        .Where(item => item.Field == field && item.Literal is not null).Take(2).ToArray() is
            [ { Status: CandidateLexicon.Candidate, Normalized: { Length: > 0 } } one ] ? one : null;

    /// <summary>Retain disagreement or a nonempty but unresolved value as a separate restriction.</summary>
    private static bool Unclear(ApplicabilityRow row, string field) =>
        row.Fields.Any(item => item.Field == field && !string.IsNullOrWhiteSpace(item.Literal)) && Field(row, field) is null;

    /// <summary>Return a check only when both source and target actually locate the requested field.</summary>
    private static ApplicabilityCheck? Check(ApplicabilityRow source, ApplicabilityRow target, string field) =>
        Field(source, field) is { } left && Field(target, field) is { } right
            ? new(field, Equal(left.Normalized, right.Normalized), left.Evidence, right.Evidence) : null;

    /// <summary>Compare only two independently cited declared origins, never a manufacturing location or unproved value.</summary>
    private static ApplicabilityCheck? DeclaredOriginCheck(ApplicabilityRow source, ApplicabilityRow target) =>
        DeclaredOrigin(source) is { } left && DeclaredOrigin(target) is { } right
            ? new(CandidateFields.DeclaredOrigin, Equal(left.Value, right.Value), [left.Evidence], [right.Evidence]) : null;

    /// <summary>Bind the unique declared country to a value citation at row's own physical location.</summary>
    private static (string Value, ObservationEvidence Evidence)? DeclaredOrigin(ApplicabilityRow row)
    {
        if (Field(row, CandidateFields.DeclaredOrigin) is not { Normalized: { Length: 2 } country } field ||
            !country.All(char.IsAsciiLetterUpper)) return null;
        var values = field.Evidence.Where(evidence => AtValue(row.Reference.Locator, field, evidence)).Take(2).ToArray();
        return values is [var found] ? (country, found) : null;
    }

    /// <summary>Identify the actual local value, not a header, borrowed page line or similarly numbered row on another sheet.</summary>
    private static bool AtValue(ObservationLocator row, ObservationField field, ObservationEvidence evidence)
    {
        var at = evidence.Locator;
        if (row.Kind != at.Kind || string.IsNullOrWhiteSpace(evidence.Excerpt)) return false;
        return row.Kind switch
        {
            Wire.Cells => row is { Sheet: not null, Row: > 0 } && at.Sheet == row.Sheet && at.Row == row.Row &&
                at is { Column: > 0, Range.Length: > 0 } && evidence.Excerpt == field.Literal,
            Wire.CsvCell => row.Row is > 0 && at.Row == row.Row && at.Column is > 0 && evidence.Excerpt == field.Literal,
            Wire.Page => row is { Page: > 0, Fragment: > 0 } && at.Page == row.Page && at.Fragment == row.Fragment &&
                at.Row == row.Row && at.Line == row.Line && row is { Row: > 0, Line: null } or { Row: null, Line: > 0 },
            _ => false
        };
    }

    /// <summary>Parse a located literal date from row in the normalized ISO date format.</summary>
    private static DateOnly? Date(ApplicabilityRow row, string field) => DateOnly.TryParseExact(
        Field(row, field)?.Normalized, ProductWire.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : null;

    /// <summary>Require two supplied values to match using exact ordinal keys.</summary>
    private static bool Equal(string? left, string? right) => left is not null && left == right;

    /// <summary>Require two supplied values to disagree before alleging an identity mismatch.</summary>
    private static bool Different(string? left, string? right) => left is not null && right is not null && left != right;
}
