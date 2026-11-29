using System.Globalization;
using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Normalize only complete, unambiguous assertions and retain the raw supporting text.</summary>
internal static class CandidateValues
{
    private static readonly Regex NoValue = CandidateLabels.Whole(CandidateLexicon.NoValue);
    private static readonly Regex Uncertain = new(CandidateLexicon.UncertainPrefix, CandidateLabels.Matching);
    private static readonly Regex SupplierProse = new(CandidateLexicon.SupplierProse, CandidateLabels.Matching);
    private static readonly Regex Summary = CandidateLabels.Whole(CandidateLexicon.Summary);
    private static readonly Regex Identity = CandidateLabels.Whole(CandidateLexicon.Identity);
    private static readonly Regex Hs = CandidateLabels.Whole(CandidateLexicon.Hs);
    private static readonly Regex AmbiguousAmount = CandidateLabels.Whole(CandidateLexicon.AmbiguousAmount);
    private static readonly Regex BareCurrencyAmount = Measurement(CandidateLexicon.BareCurrencyUnit);
    private static readonly Regex Currencies = CandidateLabels.Whole(CandidateLexicon.CurrencyUnit);
    private static readonly Regex Mass = CandidateLabels.Whole(CandidateLexicon.Mass);
    private static readonly Regex Units = CandidateLabels.Whole(CandidateLexicon.Mass + CandidateLexicon.UnitSeparator + CandidateLexicon.OtherUnit);
    private static readonly Regex Price = Measurement(CandidateLexicon.CurrencyUnit);
    private static readonly Regex Weight = Measurement(CandidateLexicon.Mass);
    private static readonly Regex Quantity = Measurement(CandidateLexicon.Mass + CandidateLexicon.UnitSeparator + CandidateLexicon.OtherUnit);
    private static readonly Dictionary<string, string> CountryAliases = Aliases(CandidateLexicon.Countries);
    private static readonly Dictionary<string, string> UnitAliases = Aliases(CandidateLexicon.UnitAliases);

    /// <summary>Create one assertion from an exact raw value and its evidence; declared units come only from located cells.</summary>
    internal static CandidateAssertion Create(string field, string raw, IReadOnlyList<CandidateEvidence> evidence,
        IEnumerable<string>? declaredUnits = null, bool nativeNumber = false)
    {
        var value = raw.Trim();
        var (normalized, unit) = value.Length switch
        {
            0 or > Policy.MaxCandidateValue => (null, null),
            _ when IsUncertain(value) => (null, null),
            _ when Measure(field) is { } regex => NormalizeMeasure(field, value, regex, declaredUnits ?? [], nativeNumber),
            _ => (NormalizeText(field, value), null)
        };
        return new(field, raw, normalized, unit, normalized is null ? CandidateLexicon.Unresolved : CandidateLexicon.Candidate, evidence);
    }

    /// <summary>Return the applicable recognized unit column for a measured field, not an inferred default.</summary>
    internal static string? UnitField(string field) => field switch
    {
        CandidateFields.UnitCost or CandidateFields.ExtendedCost or CandidateFields.DeclaredValue => CandidateFields.Currency,
        CandidateFields.NetMass => CandidateFields.MassUnit,
        CandidateFields.Quantity => CandidateFields.QuantityUnit,
        _ => null
    };

    /// <summary>Normalize an explicit currency or unit for the given measurement field.</summary>
    internal static string? CanonicalUnit(string field, string unit)
    {
        var text = unit.Trim();
        var matcher = UnitField(field) switch
        {
            CandidateFields.Currency => Currencies,
            CandidateFields.MassUnit => Mass,
            CandidateFields.QuantityUnit => Units,
            _ => null
        };
        if (matcher is null || !matcher.IsMatch(text)) return null;
        return UnitAliases.TryGetValue(text, out var canonical) ? canonical :
            matcher == Currencies ? text.ToUpperInvariant() : text.ToLowerInvariant();
    }

    /// <summary>Check that a stored text value can identify a physical part row, rather than a summary or placeholder.</summary>
    internal static bool IsIdentity(string text)
    {
        var value = text.Trim();
        return value.Length is > 0 and <= Policy.MaxCandidateValue &&
            !IsUncertain(value) && !IsSummary(value) && Identity.IsMatch(value);
    }

    /// <summary>Detect explicit total labels without interpreting an amount as a total.</summary>
    internal static bool IsSummary(string text) => Summary.IsMatch(text.Trim());

    /// <summary>Recognize an explicit but unsupported value after an unpunctuated OCR label.</summary>
    internal static bool HasAbstainingValue(string field, string text) =>
        NoValue.IsMatch(text) || Measure(field)?.IsMatch(text) == true ||
        (UnitField(field) == CandidateFields.Currency && BareCurrencyAmount.IsMatch(text));

    /// <summary>Detect literal absence and language qualifying or denying the identified value.</summary>
    private static bool IsUncertain(string value) => NoValue.IsMatch(value) || Uncertain.IsMatch(value);

    /// <summary>Compare canonical values; decimal presentation and HS punctuation do not create conflicts.</summary>
    internal static string ComparisonKey(CandidateAssertion assertion)
    {
        var value = assertion.NormalizedValue!;
        if (Measure(assertion.Field) is not null) return ComparableNumber(value);
        return assertion.Field == CandidateFields.SuggestedHs ? new(value.Where(char.IsAsciiDigit).ToArray()) : value;
    }

    /// <summary>Normalize a nonnumeric assertion only when it matches the grammar for its field.</summary>
    private static string? NormalizeText(string field, string value) => field switch
    {
        CandidateFields.DocumentType or CandidateFields.DocumentDate or CandidateFields.ValidFrom or CandidateFields.ValidTo => CandidateMetadata.Normalize(field, value),
        CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin => CountryAliases.GetValueOrDefault(value),
        CandidateFields.Supplier => value.Any(char.IsLetterOrDigit) && !value.Any(char.IsControl) &&
            !SupplierProse.IsMatch(value) ? value : null,
        CandidateFields.SuggestedHs or CandidateFields.DocumentConfirmedHs => Hs.IsMatch(value) ? value : null,
        _ => IsIdentity(value) ? value : null
    };

    /// <summary>Select only the grammar applicable to the requested field and measurement basis.</summary>
    private static Regex? Measure(string field) => UnitField(field) switch
    {
        CandidateFields.Currency => Price,
        CandidateFields.MassUnit => Weight,
        CandidateFields.QuantityUnit => Quantity,
        _ => null
    };

    /// <summary>Build the anchored grammar for an amount plus an optional prefix and suffix from the supplied unit pattern.</summary>
    private static Regex Measurement(string units) => new(CandidateLexicon.MeasureStart + units + CandidateLexicon.MeasureMiddle +
        CandidateLexicon.Amount + CandidateLexicon.MeasureSuffix + units + CandidateLexicon.MeasureEnd, CandidateLabels.Matching);

    /// <summary>Require one consistent, explicit unit and a number representable without dropping source precision.</summary>
    private static (string?, string?) NormalizeMeasure(string field, string value, Regex regex,
        IEnumerable<string> declaredUnits, bool nativeNumber)
    {
        var parts = regex.Match(value);
        if (!parts.Success) return default;
        var units = declaredUnits.Concat(new[] { parts.Groups[1].Value, parts.Groups[3].Value }.Where(unit => unit.Length > 0))
            .Select(unit => CanonicalUnit(field, unit)).Distinct().Take(2).ToArray();
        if (units.Length != 1 || units[0] is null) return default;

        var rawAmount = parts.Groups[2].Value;
        if (!nativeNumber && AmbiguousAmount.IsMatch(rawAmount)) return default;
        var literal = new string(rawAmount.Where(character => !char.IsWhiteSpace(character)).ToArray()).Replace(',', '.');
        return (literal.TrimStart('+'), units[0]);
    }

    /// <summary>Produce an exact comparison key for the invariant numeral, without float rounding or decimal underflow.</summary>
    private static string ComparableNumber(string value)
    {
        var unsigned = value.TrimStart('-');
        var exponentIndex = unsigned.AsSpan().IndexOfAny('e', 'E');
        var coefficient = exponentIndex < 0 ? unsigned : unsigned[..exponentIndex];
        int exponent = exponentIndex < 0 ? 0 : int.Parse(unsigned.AsSpan(exponentIndex + 1), CultureInfo.InvariantCulture);
        int point = coefficient.IndexOf('.');
        if (point >= 0) exponent -= coefficient.Length - point - 1;
        var digits = new string(coefficient.Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        var significant = digits.TrimEnd('0');
        if (significant.Length == 0) return CandidateLexicon.Zero;
        exponent += digits.Length - significant.Length;
        return string.Concat(value[0] == '-' ? CandidateLexicon.NegativeSign : string.Empty,
            significant, CandidateLexicon.ExponentSign, exponent.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Read canonical-key and alternative-literal pairs from the controlled resource table.</summary>
    internal static Dictionary<string, string> Aliases(string list)
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var clause in list.Split(';'))
        {
            var entry = clause.Split('=', 2);
            foreach (var alias in entry[1].Split('|')) aliases.Add(alias, entry[0]);
        }
        return aliases;
    }
}
