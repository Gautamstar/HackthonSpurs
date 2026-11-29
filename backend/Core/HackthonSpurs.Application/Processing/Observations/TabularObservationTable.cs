using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Interpret a row inside one narrowly recognized native table, preserving exact column citations.</summary>
/// <param name="schema">The uniquely recognized table profile.</param>
/// <param name="headers">The literal source cells that opened this table.</param>
internal sealed class TabularObservationTable(TabularObservationSchema schema, ObservationEvidence[] headers)
{
    /// <summary>Open one independent native table from the literal header cells in the given lane.</summary>
    internal static TabularObservationTable? From(ObservationEvidence[] headers, bool workbook) =>
        TabularObservationSchema.Find(headers, workbook) is { } selected ? new(selected, headers) : null;

    /// <summary>Read a distinct physical row without borrowing any cells, units, scope, or certifications from elsewhere.</summary>
    internal ObservationRow? Read(string key, ObservationLocator locator, ObservationEvidence[] cells,
        IReadOnlySet<int>? nativeNumbers = null)
    {
        if (cells.Any(cell => cell.Locator.Column > headers[^1].Locator.Column || cell.Locator.Column < headers[0].Locator.Column))
            return null;
        var indexed = cells.ToDictionary(cell => cell.Locator.Column!.Value);
        var fields = new List<ObservationField>();
        var unitColumns = headers.Where(heading => schema.Mapping.GetValueOrDefault(heading.Excerpt.Trim()) is
            CandidateFields.Currency or CandidateFields.QuantityUnit)
            .ToDictionary(heading => schema.Mapping[heading.Excerpt.Trim()]);
        foreach (var header in headers)
        {
            if (!indexed.TryGetValue(header.Locator.Column!.Value, out var value)) continue;
            var field = schema.Mapping.GetValueOrDefault(header.Excerpt.Trim());
            fields.Add(field is not null && !string.IsNullOrWhiteSpace(value.Excerpt)
                ? Interpret(field, header, value, unitColumns, indexed, nativeNumbers?.Contains(header.Locator.Column.Value) == true)
                : new(ObservationWire.SourceText, value.Excerpt, null, null, ObservationWire.Observed, [value]));
        }

        if (!schema.Identities.All(expected => fields.Any(field => field.Field == expected && field.Status == CandidateLexicon.Candidate)))
            return null;

        var issues = new List<string>();
        if (fields.Any(field => field.Status == CandidateLexicon.Unresolved)) issues.Add(ObservationWire.Uncertain);
        if (schema.Material && fields.All(field => field.Field != CandidateFields.Quantity)) issues.Add(ObservationWire.MissingFields);
        if (fields.Any(field => field.Field == ObservationWire.SourceText && !string.IsNullOrWhiteSpace(field.Literal)))
            issues.Add(ObservationWire.UnmappedFields);
        var label = fields.Single(field => field.Field == schema.Identities[0]).Literal;
        return new(key, schema.Material ? ObservationWire.Material : ObservationWire.SourceRow, null, label, locator, fields, issues);
    }

    /// <summary>Normalize only the value at its column, citing any additional measurement basis printed on the same row.</summary>
    private static ObservationField Interpret(string field, ObservationEvidence header, ObservationEvidence value,
        Dictionary<string, ObservationEvidence> unitColumns, Dictionary<int, ObservationEvidence> row, bool nativeNumber)
    {
        bool invoiceAmount = field is TabularSchemas.InvoiceTotal or TabularSchemas.InvoiceTotalCad;
        var measure = invoiceAmount ? CandidateFields.DeclaredValue : field;
        List<ObservationEvidence> evidence = [value, header];
        List<string> units = [];
        if (field == TabularSchemas.InvoiceTotalCad) units.Add(TabularSchemas.CurrencyCad);
        else if (CandidateValues.UnitField(measure) is { } unit && unitColumns.TryGetValue(unit, out var unitHeader) &&
            row.TryGetValue(unitHeader.Locator.Column!.Value, out var unitValue) && !string.IsNullOrWhiteSpace(unitValue.Excerpt))
        {
            evidence.AddRange([unitValue, unitHeader]);
            units.Add(unitValue.Excerpt);
        }

        var raw = value.Excerpt;
        var plain = raw.Trim();
        var parsed = CandidateValues.Create(measure, raw, [], units, nativeNumber);
        var normalized = measure switch
        {
            CandidateFields.Currency => CandidateValues.CanonicalUnit(CandidateFields.UnitCost, plain),
            CandidateFields.QuantityUnit => CandidateValues.CanonicalUnit(CandidateFields.Quantity, plain),
            CandidateLexicon.Description or TabularSchemas.CustomerName => plain.Length is > 0 and <= Policy.MaxCandidateValue &&
                !plain.Any(char.IsControl) ? plain : null,
            _ => parsed.NormalizedValue
        };
        return new(field == CandidateFields.QuantityUnit ? ObservationWire.Unit : field, raw,
            normalized, parsed.Unit, normalized is null ? CandidateLexicon.Unresolved : CandidateLexicon.Candidate, evidence);
    }
}
