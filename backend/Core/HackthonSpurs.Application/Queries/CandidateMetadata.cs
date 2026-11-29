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

    /// <summary>Normalize an explicit type or an unambiguous calendar date, never an Excel serial or timestamp.</summary>
    internal static string? Normalize(string field, string value)
    {
        if (field == CandidateFields.DocumentType) return Types.GetValueOrDefault(value);
        HashSet<DateOnly> dates = [];
        foreach (string format in NumericFormats)
            if (DateOnly.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) dates.Add(date);
        foreach (var culture in NamedCultures)
            if (DateOnly.TryParseExact(value, NamedFormats, culture, DateTimeStyles.None, out var date)) dates.Add(date);
        return dates.Count == 1 ? dates.Single().ToString(NumericFormats[0], CultureInfo.InvariantCulture) : null;
    }
}
