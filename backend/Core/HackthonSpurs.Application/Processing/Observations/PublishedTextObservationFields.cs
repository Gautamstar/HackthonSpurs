using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Map explicit text headers and literal values without granting review or product authority.</summary>
internal static class PublishedTextObservationFields
{
    private static readonly Dictionary<string, string> Aliases = ObservationHeaders.Aliases.Split('|')
        .Select(entry => entry.Split('=')).ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolve an exact bounded heading, including its explicitly printed measurement unit.</summary>
    internal static (string? Field, string? Unit) Heading(string text)
    {
        var key = text.Trim();
        if (key.Length is 0 or > Policy.MaxCandidateHeading) return default;
        var (field, unit) = CandidateLabels.Heading(key);
        field = Aliases.GetValueOrDefault(key) ?? field ?? CandidateMetadata.Field(key) ?? OcrGeometryColumns.CreateColumn(0, key).Field;
        if (field is null && CandidateMetadata.IsValidityStartLabel(key)) field = CandidateFields.ValidFrom;
        return (field == CandidateLexicon.Address ? null : field, unit);
    }

    /// <summary>Check a whole standalone label's lexical shape without assigning a documentary field or reading its value.</summary>
    internal static bool IsStandaloneLabel(string text)
    {
        if (text.Length is 0 or > Policy.MaxCandidateHeading) return false;
        var choices = CandidateLabels.ExactStandaloneFields(text).Concat(new[]
        {
            Aliases.GetValueOrDefault(text), CandidateMetadata.Field(text),
            CandidateMetadata.IsValidityStartLabel(text) ? CandidateFields.ValidFrom : null
        }.OfType<string>()).Distinct(StringComparer.Ordinal).Take(2).ToArray();
        return choices is [var sole] && !CandidateLabels.IsAuxiliary(sole);
    }

    /// <summary>Retain literal evidence without assigning any meaning to the source text of an unknown field.</summary>
    internal static ObservationField Raw(ObservationLocator locator, string text) =>
        new(ObservationWire.SourceText, text, null, null, ObservationWire.Observed, [new(locator, text)]);

    /// <summary>Interpret observed columns under their own exact headers; attach only row-local measurement units.</summary>
    internal static IReadOnlyList<ObservationField> Table(
        IReadOnlyList<ObservationEvidence> headings, IReadOnlyList<ObservationEvidence?> values)
    {
        var mapped = headings.Select(item => Heading(item.Excerpt)).ToArray();
        List<CandidateAssertion> assertions = [];
        List<(int? Assertion, ObservationField Field)> other = [];
        for (int index = 0; index < headings.Count; index++)
        {
            var (field, unit) = mapped[index];
            var value = values[index];
            if (field is null)
            {
                if (value is not null) other.Add((null, Raw(value.Locator, value.Excerpt)));
                continue;
            }
            if (string.IsNullOrWhiteSpace(value?.Excerpt))
            {
                var evidence = value is null ? new[] { headings[index] } : new[] { value, headings[index] };
                other.Add((null, new(Name(field), value?.Excerpt, null, null, ObservationWire.Missing, evidence)));
                continue;
            }
            List<ObservationEvidence> source = [value, headings[index]];
            List<string> units = [];
            if (unit is not null) units.Add(unit);
            var unitField = CandidateValues.UnitField(field);
            if (unitField is not null)
            {
                for (int column = 0; column < mapped.Length; column++)
                {
                    if (mapped[column].Field != unitField || values[column] is not { } observed ||
                        string.IsNullOrWhiteSpace(observed.Excerpt)) continue;
                    units.Add(observed.Excerpt);
                    source.AddRange([observed, headings[column]]);
                }
            }
            if (source[0].Excerpt.Length > Policy.MaxCandidateValue)
            {
                other.Add((null, new(Name(field), value.Excerpt, null, null, CandidateLexicon.Unresolved, source)));
                continue;
            }
            var assertion = Parse(field, value.Excerpt, units);
            other.Add((assertions.Count, Field(assertion, source)));
            var precision = OcrGeometryColumns.CreateColumn(index, headings[index].Excerpt);
            if (!OcrGeometryColumns.HasExpectedPrecision(precision, value.Excerpt) ||
                precision.GeometryAlias && OcrTableCandidates.IsAnchor(precision.Field) &&
                !OcrGeometryColumns.IsDataAnchor(precision, value.Excerpt))
                assertion = assertion with { NormalizedValue = null, Status = CandidateLexicon.Unresolved };
            assertions.Add(assertion);
        }
        CandidateConflicts.Mark(assertions);
        return other.Select(item => item.Assertion is { } ordinal
            ? Field(assertions[ordinal], item.Field.Evidence) : item.Field).ToArray();
    }

    /// <summary>Parse one bounded literal field without inferring numeric formats from textual separators.</summary>
    internal static CandidateAssertion Parse(string field, string raw, IReadOnlyList<string> units)
    {
        var candidate = CandidateValues.Create(field, raw, [], units);
        if (field is CandidateLexicon.Description or TrackerWire.Revision && !string.IsNullOrWhiteSpace(raw.Trim()) &&
            !raw.Any(char.IsControl) && raw.Length <= Policy.MaxCandidateValue)
            return candidate with { NormalizedValue = raw.Trim(), Status = CandidateLexicon.Candidate };
        return candidate;
    }

    /// <summary>Map a legacy assertion and its resolved physical source excerpts into the observation envelope.</summary>
    internal static ObservationField Field(CandidateAssertion candidate, IReadOnlyList<ObservationEvidence> evidence) =>
        new(Name(candidate.Field), candidate.RawValue, candidate.NormalizedValue, candidate.Unit, candidate.Status, evidence);

    /// <summary>Use public observation field names where the evidence rules use a distinct internal label.</summary>
    private static string Name(string field) => field switch
    {
        CandidateFields.QuantityUnit => ObservationWire.Unit,
        _ => field
    };
}
