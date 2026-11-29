using System.Globalization;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recover only a single explicitly bounded invoice item without replacing the stored raw transcript rows.</summary>
internal static class PublishedInvoiceObservations
{
    private static readonly Dictionary<string, string> Headers = CandidateValues.Aliases(InvoiceObservation.HeaderLabels);
    private static readonly Dictionary<string, string> Items = CandidateValues.Aliases(InvoiceObservation.ItemLabels);
    private static readonly HashSet<string> Titles = new(InvoiceObservation.Titles.Split('|'), StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Sections = new(InvoiceObservation.Sections.Split('|'), StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Totals = new(InvoiceObservation.Totals.Split('|'), StringComparer.OrdinalIgnoreCase);

    private static readonly string[] RequiredFields =
    [
        CandidateFields.DocumentType, CandidateFields.InvoiceNumber, CandidateFields.DocumentDate,
        CandidateFields.Supplier, CandidateLexicon.Description, CandidateFields.PartId, CandidateFields.LotId,
        CandidateFields.Quantity, CandidateFields.UnitCost, CandidateFields.ExtendedCost, CandidateFields.DeclaredOrigin
    ];

    /// <summary>Distinguish a complete usable invoice from page-layout cautions without removing any published issue.</summary>
    internal static bool HasCompleteBusinessResult(List<ObservationRow> rows, HashSet<string> issues) =>
        rows.Count > 0 && rows[^1] is { Kind: ObservationWire.Material, Issues.Count: 0 } item &&
        item.RowKey.EndsWith(InvoiceObservation.ItemKeySuffix, StringComparison.Ordinal) &&
        RequiredFields.All(key => item.Fields.Count(field => field.Field == key &&
            field is { Status: CandidateLexicon.Candidate, Literal: not null, Normalized: not null }) == 1) &&
        issues.All(IsLayoutCaution) && rows.All(row => row.Issues.All(IsLayoutCaution));

    /// <summary>Allow only these two known non-actionable cautions in an otherwise complete single-item invoice.</summary>
    private static bool IsLayoutCaution(string code) =>
        code == ObservationWire.Unattributed || code == Errors.OcrRecordBoundariesUnverified.Code;

    /// <summary>Append a provisional item from one complete page in publication, preserving rows and their original ordinals.</summary>
    internal static void Read(JsonElement publication, List<ObservationRow> rows, HashSet<string> issues, CancellationToken ct)
    {
        var fragments = publication.GetProperty(WireFields.Fragments);
        if (fragments.GetArrayLength() != 1 || rows.Count == 0 || rows.Any(row =>
            row.Locator.Page != 1 || row.Locator.Fragment != 1 || row.Kind is ObservationWire.Material or ObservationWire.Declaration)) return;
        var source = fragments[0];
        var locator = source.GetProperty(WireFields.Locator);
        if (locator.GetProperty(WireFields.Kind).GetString() != Wire.Page) return;
        var text = source.GetProperty(WireFields.Text).GetString();
        if (string.IsNullOrWhiteSpace(text)) return;
        var pairs = publication.GetProperty(WireFields.ReaderVersion).GetString() == Wire.LocalPdfVersion ?
            InvoiceGeometryPairs.Read(source, text, ct) : [];
        if (ReadFields(text, pairs, ct) is not { } match)
        {
            if (publication.GetProperty(WireFields.ReaderVersion).GetString()?.StartsWith(Wire.SpurTablePrefix, StringComparison.Ordinal) == true)
                LocalizedInvoiceTable.Append(text, rows, ct);
            return;
        }
        var part = match.Single(field => field.Field == CandidateFields.PartId);
        var line = part.Evidence[0].Locator;
        var local = new List<string>();
        if (match.Any(field => field.Status == CandidateLexicon.Unresolved)) local.Add(ObservationWire.Uncertain);
        if (RequiredFields.Any(key => key != CandidateFields.ExtendedCost && match.All(field => field.Field != key)))
            local.Add(ObservationWire.MissingFields);
        if (match.All(field => field.Field != CandidateFields.ExtendedCost)) local.Add(ObservationWire.MissingPriceBasis);
        if (rows.Count >= Policy.MaxCandidateAssertions) throw new CandidateProjectionLimitException();
        issues.UnionWith(local);
        var key = PublishedTextObservations.Key(line) + InvoiceObservation.ItemKeySuffix;
        rows.Add(new(key, ObservationWire.Material, null, part.Literal, line, match, local));
    }

    /// <summary>Gather unique same-line pairs under one named section; never borrow adjacent, repeated or foreign labels from text.</summary>
    private static List<ObservationField>? ReadFields(string text, Dictionary<int, (string Label, string Value)> pairs, CancellationToken ct)
    {
        List<ObservationField> fields = [];
        ObservationField? total = null;
        string? title = null;
        bool inside = false;
        int number = 0;
        using var input = new StringReader(text);
        while (input.ReadLine() is { } physicalLine)
        {
            ct.ThrowIfCancellationRequested();
            if (++number > InvoiceObservation.MaxLines) return null;
            var line = physicalLine.Trim();
            if (line.Length == 0) continue;
            var place = new ObservationLocator(Wire.Page, Page: 1, Fragment: 1, Line: number);
            var isPair = TryPair(line, out var label, out var value);
            if (!isPair && pairs.TryGetValue(number, out var located))
            {
                (label, value) = located;
                isPair = true;
            }
            if (Titles.Contains(line))
            {
                if (title is not null || inside) return null;
                title = line;
                fields.Add(new(CandidateFields.DocumentType, line, InvoiceObservation.DocumentType, null,
                    CandidateLexicon.Candidate, [new(place, physicalLine)]));
                continue;
            }
            if (Sections.Contains(line.TrimEnd(':')) || isPair && value.Length == 0 && Sections.Contains(label))
            {
                if (title is null || inside || !fields.Any(IsInvoiceNumber)) return null;
                inside = true;
                continue;
            }
            if (inside && isPair && IsRule(label) && IsRule(value) && total is null) continue;
            if (isPair && Totals.Contains(label))
            {
                if (!inside || total is not null || value.Length == 0) return null;
                total = Create(CandidateFields.ExtendedCost, value, place, physicalLine);
                continue;
            }
            var key = isPair && (inside || title is not null) ? (inside ? Items : Headers).GetValueOrDefault(label) : null;
            if (inside && total is not null)
            {
                // A second item or unexpected pair after the invoice total invalidates the one-item reading.
                if (isPair) return null;
                continue;
            }
            if (key is null)
            {
                if (inside || (isPair && Items.ContainsKey(label))) return null;
                continue;
            }
            if (value.Length == 0 || fields.Any(field => field.Field == key)) return null;
            var field = key == CandidateFields.Supplier ? InvoiceTranscriptParties.Read(input, ref number, place, physicalLine, value)
                : Create(key, value, place, physicalLine);
            if (field is null) return null;
            fields.Add(field);
        }
        if (!inside || !fields.Any(field => field is { Field: CandidateFields.PartId, Status: CandidateLexicon.Candidate }) ||
            !fields.Any(field => field.Field == CandidateLexicon.Description)) return null;
        if (total is not null && AgreesWithItem(fields, total)) fields.Add(total);
        return fields;
    }

    /// <summary>Read an exact two-column transcript table row or one explicit colon-separated label and value.</summary>
    internal static bool TryPair(string text, out string label, out string value)
    {
        label = value = string.Empty;
        if (text.Length > Policy.MaxOcrCandidateTableLine) return false;
        var pipe = text.Contains('|');
        if (pipe && ((text[0] == '|') != (text[^1] == '|'))) return false;
        var content = pipe && text is ['|', .., '|'] ? text[1..^1] : text;
        var cells = pipe ? content.Split('|', 3) : content.Contains('\t') ? content.Split('\t', 3) : content.Split(':', 2);
        if (cells.Length != 2) return false;
        label = cells[0].Trim();
        value = cells[1].Trim();
        return label.Length is > 0 and <= Policy.MaxCandidateHeading && value.Length <= Policy.MaxCandidateValue &&
            !label.Any(char.IsControl) && !value.Any(char.IsControl);
    }

    /// <summary>Recognize the Markdown ruler used between a named two-column section and its explicit pairs.</summary>
    internal static bool IsRule(string text) => text.Trim(':') is { Length: >= 3 } rule && rule.All(character => character == '-');

    /// <summary>Require a normalized printed invoice identity, not a generic title or tentative occurrence.</summary>
    private static bool IsInvoiceNumber(ObservationField field) =>
        field is { Field: CandidateFields.InvoiceNumber, Status: CandidateLexicon.Candidate };

    /// <summary>Parse one located pair with the existing field grammar, retaining any invoice-specific localized literal verbatim.</summary>
    internal static ObservationField Create(string key, string literal, ObservationLocator place, string line)
    {
        var normalizedInput = literal;
        if (key == CandidateFields.Quantity && literal.EndsWith(InvoiceObservation.SpanishUnits, StringComparison.OrdinalIgnoreCase))
            normalizedInput = literal[..^InvoiceObservation.SpanishUnits.Length] + InvoiceObservation.QuantityUnits;
        if (key == CandidateFields.DeclaredOrigin && string.Equals(literal, InvoiceObservation.SpanishCanada, StringComparison.OrdinalIgnoreCase))
            normalizedInput = TrackerWire.Canada;
        if (key == CandidateFields.DocumentDate && DateOnly.TryParseExact(literal, InvoiceObservation.SpanishDateFormat,
            CultureInfo.GetCultureInfo(HsWire.Spanish), DateTimeStyles.None, out var date))
            normalizedInput = date.ToString(CandidateLexicon.NumericDateFormats.Split('|')[0], CultureInfo.InvariantCulture);
        return PublishedTextObservationFields.Field(PublishedTextObservationFields.Parse(key, normalizedInput, []) with
            { RawValue = literal }, [new(place, line)]);
    }

    /// <summary>Attach the printed invoice total to the item only when its explicit quantity and price exactly account for it.</summary>
    private static bool AgreesWithItem(List<ObservationField> fields, ObservationField total)
    {
        var quantity = fields.SingleOrDefault(field => field.Field == CandidateFields.Quantity);
        var price = fields.SingleOrDefault(field => field.Field == CandidateFields.UnitCost);
        if (price?.Unit is null || total.Unit != price.Unit || !ReadDecimal(quantity, out var count) ||
            !ReadDecimal(price, out var unit) || !ReadDecimal(total, out var amount) || count <= 0 || unit < 0 || amount < 0)
            return false;
        try { return count * unit == amount; }
        catch (OverflowException) { return false; }
    }

    /// <summary>Reject precision or scale outside exact decimal representation for amount comparisons.</summary>
    private static bool ReadDecimal(ObservationField? field, out decimal value)
    {
        value = 0;
        return field is { Status: CandidateLexicon.Candidate, Normalized: { } text, Unit: not null } &&
            text.Count(char.IsAsciiDigit) <= InvoiceObservation.MaxComparisonDigits &&
            decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
    }
}
