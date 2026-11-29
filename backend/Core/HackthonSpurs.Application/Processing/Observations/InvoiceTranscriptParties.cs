using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Separate a supplier label/value from the bounded two-column supplier-and-buyer Markdown table.</summary>
internal static class InvoiceTranscriptParties
{
    private static readonly Dictionary<string, string> Headlines = CandidateValues.Aliases(InvoiceObservation.HeaderLabels);
    private static readonly Dictionary<string, string> ItemLabels = CandidateValues.Aliases(InvoiceObservation.ItemLabels);
    private static readonly HashSet<string> Buyers = new(InvoiceObservation.BuyerHeadings.Split('|'), StringComparer.OrdinalIgnoreCase);

    /// <summary>Read the supplier's literal, and consume two further lines only for a known role heading pair.</summary>
    /// <param name="source">Reader positioned after the current role or field line.</param>
    /// <param name="number">Physical transcript line count including blank lines.</param>
    /// <param name="place">Current page, fragment and physical line coordinate.</param>
    /// <param name="physicalLine">Exact transcript text containing the current role or field.</param>
    /// <param name="value">The possible supplier value or the second role heading.</param>
    internal static ObservationField? Read(StringReader source, ref int number, ObservationLocator place,
        string physicalLine, string value)
    {
        if (!Buyers.Contains(value))
            return LooksLikeLabel(value) ? null :
                PublishedInvoiceObservations.Create(CandidateFields.Supplier, value, place, physicalLine);

        if (number + 2 > InvoiceObservation.MaxLines || !TryMarkdownPair(physicalLine, out _, out _) ||
            !TryMarkdownPair(source.ReadLine(), out var left, out var right) ||
            !PublishedInvoiceObservations.IsRule(left) || !PublishedInvoiceObservations.IsRule(right) ||
            source.ReadLine() is not { } values || !TryMarkdownPair(values, out var supplier, out var buyer) ||
            !HasPartyValue(supplier) || !HasPartyValue(buyer)) return null;

        number += 2;
        var supplierField = PublishedInvoiceObservations.Create(CandidateFields.Supplier, supplier,
            place with { Line = number }, values);
        return supplierField with { Evidence = [supplierField.Evidence[0], new(place, physicalLine)] };
    }

    /// <summary>Trust only a complete two-cell Markdown row, not a colon assignment, heading mention or third cell.</summary>
    /// <param name="source">Untrimmed transcript line; null means the layout is truncated.</param>
    private static bool TryMarkdownPair(string? source, out string left, out string right)
    {
        left = right = string.Empty;
        return source?.Trim() is ['|', .., '|'] row && PublishedInvoiceObservations.TryPair(row, out left, out right);
    }

    /// <summary>Accept a nonempty party cell containing letters, not a ruler or another known document label.</summary>
    /// <param name="value">Trimmed cell in the party data row.</param>
    private static bool HasPartyValue(string value) => value.Any(char.IsLetter) && !LooksLikeLabel(value);

    /// <summary>Recognize a label that cannot be treated as a business party's name.</summary>
    /// <param name="value">Trimmed source literal.</param>
    private static bool LooksLikeLabel(string value) =>
        Buyers.Contains(value) || Headlines.ContainsKey(value) || ItemLabels.ContainsKey(value);
}
