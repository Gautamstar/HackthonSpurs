using System.Globalization;
using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Recognize bounded explicitly named documentary metadata without inferring scope or validity.</summary>
internal static class CandidateMetadata
{
    private static readonly (string Field, string Pattern)[] Patterns =
    [
        (CandidateFields.DocumentDate, CandidateLexicon.DocumentDateLabel),
        (CandidateFields.DocumentType, CandidateLexicon.DocumentTypeLabel),
        (CandidateFields.ValidTo, CandidateLexicon.ValidToLabel)
    ];
    private static readonly (string Field, Regex Pattern)[] Headings = Patterns
        .Select(rule => (rule.Field, CandidateLabels.Whole(rule.Pattern.Replace(" ", CandidateLexicon.LabelSpace)))).ToArray();
    private static readonly Regex ValidityStart = CandidateLabels.Whole(
        CandidateLexicon.ValidFromLabel.Replace(" ", CandidateLexicon.LabelSpace));
    private static readonly string[] NumericFormats = CandidateLexicon.NumericDateFormats.Split('|');
    private static readonly string[] NamedFormats = CandidateLexicon.NamedDateFormats.Split('|');
    private static readonly CultureInfo[] NamedCultures =
    [CultureInfo.GetCultureInfo(CandidateLexicon.EnglishDateCulture), CultureInfo.GetCultureInfo(CandidateLexicon.FrenchDateCulture)];
    private static readonly Dictionary<string, string> Types = CandidateValues.Aliases(CandidateLexicon.DocumentTypes);
    private static readonly string CertificateAliasPattern = string.Concat('(', string.Join('|', Types
        .Where(pair => pair.Value == ProductWire.OriginCertificate).Select(pair => pair.Key)
        .Concat(CandidateLexicon.AdditionalOriginCertificateAliases.Split('|'))
        .Select(alias => string.Join(CandidateLexicon.LabelSpace, alias.Split(' ').Select(Regex.Escape)))), ')');
    private static readonly string CertificateReference = CandidateLexicon.OriginCertificateTitleSuffix.Replace(" ", CandidateLexicon.LabelSpace);
    private static readonly string DraftPrefix = CandidateLexicon.OriginCertificateDraftPrefix.Replace(" ", CandidateLexicon.LabelSpace);
    private static readonly string DraftSuffix = CandidateLexicon.OriginCertificateDraftSuffix.Replace(" ", CandidateLexicon.LabelSpace);
    private static readonly Regex CertificateTitle = CandidateLabels.Whole(CertificateAliasPattern + CertificateReference);
    private static readonly Regex DraftCertificateTitle = CandidateLabels.Whole(string.Join('|',
        DraftPrefix + CertificateAliasPattern + CertificateReference,
        CertificateAliasPattern + DraftSuffix + CertificateReference,
        CertificateAliasPattern + CertificateReference + DraftSuffix));

    /// <summary>Map an exact heading to one metadata field, without interpreting a generic date or type label.</summary>
    internal static string? Field(string text)
    {
        foreach (var heading in Headings)
            if (heading.Pattern.IsMatch(text)) return heading.Field;
        return null;
    }

    /// <summary>Recognize an explicit validity-start label without treating a generic date as an endpoint.</summary>
    internal static bool IsValidityStartLabel(string label) => ValidityStart.IsMatch(label);

    /// <summary>Check whether field belongs to the independently appended metadata projection.</summary>
    internal static bool IsMetadata(string field) => field is
        CandidateFields.DocumentDate or CandidateFields.DocumentType or CandidateFields.ValidFrom or CandidateFields.ValidTo;

    /// <summary>Keep exact historical first titles in their original projection lane to preserve assertion ordinals.</summary>
    internal static bool IsHistoricalTitle(string title) => Types.ContainsKey(title);

    /// <summary>Return the certificate type phrase from a whole title, preserving the literal descriptor for an unresolved draft.</summary>
    internal static string? CertificateTitleValue(string title)
    {
        var match = CertificateTitle.Match(title);
        if (match.Success) return match.Groups[1].Value;
        return DraftCertificateTitle.IsMatch(title) ? title : null;
    }

    /// <summary>Identify a located certificate type or exact unresolved draft observation, not generic document prose.</summary>
    internal static bool IsCertificateObservation(CandidateAssertion assertion) =>
        assertion.Field == CandidateFields.DocumentType && (assertion.NormalizedValue == ProductWire.OriginCertificate ||
            assertion.NormalizedValue is null && DraftCertificateTitle.IsMatch(assertion.RawValue.Trim()));

    /// <summary>Normalize an explicit type or an unambiguous calendar date, never an Excel serial or timestamp.</summary>
    internal static string? Normalize(string field, string value)
    {
        if (field == CandidateFields.DocumentType)
            return Types.GetValueOrDefault(value) ?? (CertificateTitle.IsMatch(value) ? ProductWire.OriginCertificate : null);
        HashSet<DateOnly> dates = [];
        foreach (string format in NumericFormats)
            if (DateOnly.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) dates.Add(date);
        foreach (var culture in NamedCultures)
            if (DateOnly.TryParseExact(value, NamedFormats, culture, DateTimeStyles.None, out var date)) dates.Add(date);
        return dates.Count == 1 ? dates.Single().ToString(NumericFormats[0], CultureInfo.InvariantCulture) : null;
    }
}
