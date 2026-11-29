using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Recognize explicit, ordered English and French evidence labels, not document layout.</summary>
internal static class CandidateLabels
{
    internal const RegexOptions Matching = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly (string Field, string Pattern)[] Patterns =
    [
        (CandidateLexicon.Address, CandidateLexicon.AddressLabel),
        (CandidateLexicon.Description, CandidateLexicon.DescriptionLabel),
        (CandidateFields.ProductId, CandidateLexicon.ProductLabel),
        (CandidateFields.PartId, CandidateLexicon.PartLabel),
        (CandidateFields.LotId, CandidateLexicon.LotLabel),
        (CandidateFields.SupplierId, CandidateLexicon.SupplierIdLabel),
        (CandidateFields.Supplier, CandidateLexicon.SupplierLabel),
        (CandidateFields.InvoiceNumber, CandidateLexicon.InvoiceLabel),
        (CandidateFields.PurchaseOrder, CandidateLexicon.PurchaseOrderLabel),
        (CandidateFields.ManufacturingOrigin, CandidateLexicon.ManufacturingOriginLabel),
        (CandidateFields.DeclaredOrigin, CandidateLexicon.DeclaredOriginLabel),
        (CandidateFields.UnitCost, CandidateLexicon.UnitCostLabel),
        (CandidateFields.ExtendedCost, CandidateLexicon.ExtendedCostLabel),
        (CandidateFields.DeclaredValue, CandidateLexicon.DeclaredValueLabel),
        (CandidateFields.LineId, CandidateLexicon.LineLabel),
        (CandidateFields.Quantity, CandidateLexicon.QuantityLabel),
        (CandidateFields.NetMass, CandidateLexicon.NetMassLabel),
        (CandidateFields.SuggestedHs, CandidateLexicon.SuggestedHsLabel),
        (CandidateFields.Currency, CandidateLexicon.CurrencyLabel),
        (CandidateFields.MassUnit, CandidateLexicon.MassUnitLabel),
        (CandidateFields.QuantityUnit, CandidateLexicon.QuantityUnitLabel),
        (CandidateFields.SupplierId, CandidateLexicon.ShortSupplierLabel)
    ];
    private static readonly (string Field, Regex Pattern, bool Standalone)[] Labels = Patterns
        .Select(rule => (rule.Field, Whole(rule.Pattern.Replace(" ", CandidateLexicon.LabelSpace)),
            rule.Pattern != CandidateLexicon.ShortSupplierLabel)).ToArray();
    internal static readonly Regex Ocr = new(CandidateLexicon.OcrLabelStart +
        string.Join(CandidateLexicon.UnitSeparator, Patterns
            .Where(rule => rule.Field == CandidateLexicon.Address || !IsAuxiliary(rule.Field))
            .Select(rule => rule.Pattern.Replace(" ", CandidateLexicon.LabelSpace))) +
        CandidateLexicon.OcrLabelEnd, Matching);

    /// <summary>Identify labels used only as context rather than as standalone field assertions.</summary>
    internal static bool IsAuxiliary(string field) => field is
        CandidateFields.Currency or CandidateFields.QuantityUnit or CandidateFields.MassUnit or
        CandidateLexicon.Address or CandidateLexicon.Description;

    /// <summary>Create a whole-string matcher for the supplied controlled pattern.</summary>
    internal static Regex Whole(string pattern) => new(CandidateLexicon.PatternStart + pattern + CandidateLexicon.PatternEnd, Matching);

    /// <summary>Match a complete explicit label, without reading values or inventing aliases.</summary>
    internal static string? Field(string text)
    {
        foreach (var label in Labels)
            if (label.Pattern.IsMatch(text)) return label.Field;
        return null;
    }

    /// <summary>Enumerate exact standalone label interpretations, excluding catalog rules that require additional context.</summary>
    internal static IEnumerable<string> ExactStandaloneFields(string text) =>
        Labels.Where(label => label.Standalone && label.Pattern.IsMatch(text)).Select(label => label.Field);

    /// <summary>Identify a workbook heading and any unit written on that heading.</summary>
    internal static (string? Field, string? Unit) Heading(string text)
    {
        var heading = text.Trim();
        if (heading.Length > Policy.MaxCandidateHeading) return default;
        if (Field(heading) is { } field) return (field, null);

        for (int index = heading.Length - 1; index >= 0; index--)
        {
            if (!char.IsWhiteSpace(heading[index]) && heading[index] != '(') continue;
            var suffix = heading[(heading[index] == '(' ? index : index + 1)..].Trim();
            if (suffix.Length > 2 && suffix[0] == '(' && suffix[^1] == ')') suffix = suffix[1..^1].Trim();
            if (Field(heading[..index].TrimEnd()) is { } measured && CandidateValues.CanonicalUnit(measured, suffix) is not null)
                return (measured, suffix);
        }
        return default;
    }
}
