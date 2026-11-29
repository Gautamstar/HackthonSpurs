using System.Text.Json;
using System.Text.RegularExpressions;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recover component rows from the observed five-column bill-of-materials table on one printed page.</summary>
internal static class PublishedPrintedBomObservations
{
    private static readonly Regex Title = new(PrintedRecord.BomHeading, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(PrintedRecord.PatternTimeoutMs));
    private static readonly string[] Fields =
        [CandidateFields.PartId, CandidateLexicon.Description, CandidateFields.Quantity, CandidateFields.QuantityUnit, CandidateFields.Supplier];

    /// <summary>Append only newly structured components to the existing observations, using one OCR reading with real word boxes.</summary>
    internal static void Read(JsonElement publication, List<ObservationRow> rows, CancellationToken ct)
    {
        var fragments = publication.GetProperty(WireFields.Fragments);
        if (fragments.GetArrayLength() != 1) return;
        var fragment = fragments[0];
        var source = fragment.GetProperty(WireFields.Locator);
        if (source.GetProperty(WireFields.Kind).GetString() != Wire.Page || source.GetProperty(Wire.Page).GetInt32() != 1 ||
            !HasBomTitle(fragment.GetProperty(WireFields.Text).GetString()) ||
            !fragment.TryGetProperty(WireFields.Method, out var method) || method.ValueKind != JsonValueKind.String || method.GetString() != Wire.Ocr) return;
        (List<OcrGeometryLine> Lines, double Height)? layout;
        try { layout = OcrGeometryLines.Read(fragment, ct); }
        catch (CandidateProjectionLimitException) { return; }
        if (layout is not { } found)
        {
            var reader = publication.GetProperty(WireFields.ReaderVersion).GetString()!;
            if (reader.StartsWith(Wire.SpurTablePrefix, StringComparison.Ordinal) ||
                reader.StartsWith(Wire.SpurPrefix, StringComparison.Ordinal))
                PrintedBomTranscript.Read(fragment.GetProperty(WireFields.Text).GetString()!, rows, ct);
            return;
        }
        ReadGeometry(found, rows, ct);
    }

    /// <summary>Locate a literal section and header in visible bands before starting an independent geometry read.</summary>
    private static void ReadGeometry((List<OcrGeometryLine> Lines, double Height) found, List<ObservationRow> rows,
        CancellationToken ct)
    {
        var section = found.Lines.FindIndex(line => IsSection(Text(line.Words)));
        if (section < 0 || section + 1 >= found.Lines.Count) return;
        int headerAt = section + 1;
        var upper = found.Lines[headerAt];
        var heading = OcrGeometryColumns.HeaderCells(upper, found.Height);
        if (!IsHeader(heading.Select(cell => cell.Text)) && headerAt + 1 < found.Lines.Count &&
            found.Lines[headerAt + 1].CenterY - upper.CenterY <= found.Height)
        {
            heading.AddRange(OcrGeometryColumns.HeaderCells(found.Lines[++headerAt], found.Height));
            heading.Sort((left, right) => left.X.CompareTo(right.X));
        }
        if (!IsHeader(heading.Select(cell => cell.Text)) ||
            heading.Zip(heading.Skip(1)).Any(pair => pair.Second.X - pair.First.X < found.Height * 2)) return;

        var locator = new ObservationLocator(Wire.Page, Page: 1, Fragment: 1);
        var starts = heading.Select(cell => OcrGeometryColumns.CreateColumn(cell.X, cell.Text)).ToArray();
        var headers = heading.Take(Fields.Length).Select(cell => new ObservationEvidence(
            locator with { Row = upper.Words.Any(word => word.X == cell.X) ? upper.Number : found.Lines[headerAt].Number }, cell.Text)).ToArray();
        ReadRows(found.Lines, headerAt, found.Height, starts, locator, headers, rows, ct);
    }

    /// <summary>Ignore loose headings and require a full BOM type title in the bounded opening text.</summary>
    internal static bool HasBomTitle(string? text) => text is not null && text.Split('\n')
        .Select(Caption).Where(line => line.Length > 0)
        .Take(PrintedRecord.TitleBudget)
        .Any(line => line.Length <= Policy.MaxCandidateHeading && Title.IsMatch(line));

    /// <summary>Match the ordered exact headings where a component's coded identity and four attributes have distinct columns.</summary>
    internal static bool IsHeader(IEnumerable<string> headings) => headings.Take(Fields.Length)
        .Select(value => PublishedTextObservationFields.Heading(value).Field).SequenceEqual(Fields);

    /// <summary>Publish completed anchored records, refusing to span broad gaps, duplicate cells or another component.</summary>
    private static void ReadRows(IReadOnlyList<OcrGeometryLine> lines, int headerAt, double height, OcrGeometryColumn[] columns,
        ObservationLocator locator, ObservationEvidence[] headers, List<ObservationRow> rows, CancellationToken ct)
    {
        var occupied = rows.Where(row => row.Kind == ObservationWire.Material).Select(row => row.Locator).ToHashSet();
        List<ObservationEvidence>[]? current = null;
        OcrGeometryLine? anchor = null;
        double previous = lines[headerAt].CenterY;
        for (int index = headerAt + 1; index < lines.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var line = lines[index];
            if (line.CenterY - previous > height * Policy.MaxOcrGeometryRowGapHeights) break;
            if (line.Words.All(word => word.Text is ['|'] && word.Height >= word.Width * 2)) continue;
            var values = OcrGeometryColumns.Align(line, columns, height);
            if (values is null) break;
            var at = locator with { Row = line.Number };
            if (values[0] is { } code && IsCode(code))
            {
                if (current is not null && anchor is not null)
                    Publish(rows, locator with { Row = anchor.Number }, headers, current, occupied);
                current = values.Take(Fields.Length).Select(value => value is null ? new List<ObservationEvidence>() :
                    new List<ObservationEvidence> { new(at, value) }).ToArray();
                anchor = line;
            }
            else if (current is not null && anchor is not null && values[0] is null &&
                line.CenterY - previous <= height * 1.45 && line.CenterY - anchor.CenterY <= height * 2.2 &&
                Extend(current, values, at))
            {
                // A visually adjacent continuation may contribute only disjoint observed fields or a supported description wrap.
            }
            else if (current is not null && values[0] is null && current.Any(cell => cell.Count == 0) &&
                values.Skip(1).Take(Fields.Length - 1).Any(value => value is not null))
            {
                // Discard one clipped record; no further continuation can restart it without a new explicit identity.
                (current, anchor) = (null, null);
            }
            else break;
            previous = line.CenterY;
        }
        if (current is not null && anchor is not null)
            Publish(rows, locator with { Row = anchor.Number }, headers, current, occupied);
    }

    /// <summary>Accept a staggered row only for new columns, or one description-only line under the same completed component.</summary>
    private static bool Extend(List<ObservationEvidence>[] cells, string?[] values, ObservationLocator at)
    {
        var present = Enumerable.Range(0, values.Length).Where(index => values[index] is not null).ToArray();
        bool wrap = present is [1] && cells.All(cell => cell.Count == 1) && values[1]!.Any(char.IsLetterOrDigit);
        if (!wrap && (present.Length == 0 || present.Any(index => index >= cells.Length || cells[index].Count != 0)))
            return false;
        foreach (var index in present) cells[index].Add(new(at, values[index]!));
        return true;
    }

    /// <summary>Append one component if all five values have trustworthy typed interpretations and no duplicate location.</summary>
    internal static void Publish(List<ObservationRow> rows, ObservationLocator locator, ObservationEvidence[] headings,
        IReadOnlyList<ObservationEvidence>[] cells, HashSet<ObservationLocator> occupied)
    {
        if (occupied.Contains(locator) || ComponentFields(headings, cells) is not { } fields) return;
        if (rows.Count >= Policy.MaxCandidateAssertions) throw new CandidateProjectionLimitException();
        rows.Add(new(PublishedTextObservations.Key(locator) + PrintedBom.KeySuffix, ObservationWire.Material, null,
            fields[0].Literal, locator, fields, []));
        occupied.Add(locator);
    }

    /// <summary>Interpret only complete five-column components using the explicitly located original cells.</summary>
    internal static ObservationField[]? ComponentFields(ObservationEvidence[] headings, IReadOnlyList<ObservationEvidence>[] cells)
    {
        if (cells.Any(cell => cell.Count == 0)) return null;
        var components = cells.Select(cell => string.Join(' ', cell.Select(item => item.Excerpt))).ToArray();
        var quantity = PublishedTextObservationFields.Parse(CandidateFields.Quantity, components[2], [components[3]]);
        var unit = CandidateValues.CanonicalUnit(CandidateFields.Quantity, components[3]);
        if (!IsCode(components[0]) || components.Any(OcrTableCandidates.IsNonRecord) || unit is null ||
            quantity is not { Status: CandidateLexicon.Candidate, Unit: not null }) return null;
        var fields = new ObservationField[Fields.Length];
        for (int index = 0; index < fields.Length; index++)
        {
            ObservationEvidence[] evidence = [.. cells[index], headings[index]];
            if (index == 2)
            {
                fields[index] = PublishedTextObservationFields.Field(quantity, [.. evidence, .. cells[3], headings[3]]);
            }
            else if (index == 3)
                fields[index] = new(ObservationWire.Unit, components[index], unit, null, CandidateLexicon.Candidate, evidence);
            else fields[index] = PublishedTextObservationFields.Field(
                PublishedTextObservationFields.Parse(Fields[index], components[index], []), evidence);
        }


        return fields.All(field => field is { Status: CandidateLexicon.Candidate, Normalized: not null }) ? fields : null;
    }

    /// <summary>Compare a complete recognized section label without treating nearby page text as a table indication.</summary>
    internal static bool IsSection(string observed) => string.Equals(PrintedBom.Section, Caption(observed), StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognize a delimited alphabetic component code or a code with a digit only within an explicit BOM table.</summary>
    private static bool IsCode(string value) => CandidateValues.IsIdentity(value) && !OcrTableCandidates.IsNonRecord(value) &&
        (value.Any(char.IsAsciiDigit) || value.Contains('-') && value.Any(char.IsAsciiLetter));

    /// <summary>Remove Markdown heading or emphasis delimiters for a caption check, not for cell values.</summary>
    private static string Caption(string value) => value.Trim().Trim('*', '#').Trim();

    /// <summary>Join only the words of one observed band for an exact label check.</summary>
    private static string Text(IEnumerable<OcrGeometryWord> words) => string.Join(' ', words.Select(word => word.Text));
}
