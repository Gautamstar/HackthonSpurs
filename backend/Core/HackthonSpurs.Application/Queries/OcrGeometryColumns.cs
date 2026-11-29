using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Establish columns only from observed, spaced header cells and require consistent left edges below them.</summary>
internal static class OcrGeometryColumns
{
    private static readonly Regex PartAlias = CandidateLabels.Whole(
        CandidateLexicon.OcrGeometryPartLabel.Replace(" ", CandidateLexicon.LabelSpace));
    private static readonly Regex HsAlias = CandidateLabels.Whole(
        CandidateLexicon.OcrGeometryHsLabel.Replace(" ", CandidateLexicon.LabelSpace));
    private static readonly Regex HsDetail = CandidateLabels.Whole(CandidateLexicon.OcrGeometryHsDetail);

    /// <summary>Read an explicit header at the given band plus up to two adjacent, aligned continuations.</summary>
    internal static OcrGeometryColumn[]? ReadHeader(IReadOnlyList<OcrGeometryLine> lines, int band, double height,
        out int continued)
    {
        continued = 0;
        var starts = HeaderCells(lines[band], height);
        if (starts.Count is < 2 or > Policy.MaxOcrCandidateTableColumns) return null;
        var columns = starts.Select(cell => CreateColumn(cell.X, cell.Text)).ToArray();
        // A heading often wraps within its column before the first data record. Never consume a line bearing a part value.
        while (continued < 2 && band + continued + 1 < lines.Count)
        {
            int next = band + continued + 1;
            if (lines[next].CenterY - lines[next - 1].CenterY > height * 1.6 ||
                Align(lines[next], columns, height) is not { } lower || HasDataAnchor(columns, lower) ||
                !ApplyContinuation(columns, lower)) break;
            continued++;
        }
        return columns.Any(column => OcrTableCandidates.IsAnchor(column.Field)) &&
            columns.Select(column => column.Field).OfType<string>().Distinct().Take(2).Count() == 2 ? columns : null;
    }

    /// <summary>Accept only known complete continuations in aligned columns, including explicitly written HS precision.</summary>
    private static bool ApplyContinuation(OcrGeometryColumn[] columns, string?[] lower)
    {
        bool continued = false;
        for (int index = 0; index < columns.Length; index++)
        {
            if (lower[index] is not { } suffix) continue;
            var column = columns[index];
            string[] heading = [.. column.Heading, suffix];
            var combined = CreateColumn(column.X, heading);
            if (combined.Field is not null)
            {
                columns[index] = combined;
                continued = true;
            }
            else if (column.Field is CandidateFields.SuggestedHs or CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin)
            {
                // Do not keep a generic HS/origin label when its adjacent suffix is not a supported basis.
                columns[index] = combined;
            }
        }
        return continued;
    }

    /// <summary>Assign words to observed starts only when their full boxes fit without crossing another column.</summary>
    internal static string?[]? Align(OcrGeometryLine line, OcrGeometryColumn[] columns, double height)
    {
        List<string>[] assigned = columns.Select(_ => new List<string>()).ToArray();
        int index = 0;
        int separatedAfter = -1;
        double leftTolerance = height * 0.8;
        double right = 0;
        foreach (var word in line.Words)
        {
            if (IsVerticalRule(word))
            {
                if (assigned[index].Count > 0) separatedAfter = index;
                continue;
            }
            if (word.X < right - height * 0.15) return null;
            if (word.X < columns[0].X - leftTolerance) return null;
            while (index + 1 < columns.Length && word.X >= columns[index + 1].X - leftTolerance) index++;
            if (index == separatedAfter) return null;
            if (index + 1 < columns.Length && word.Right > columns[index + 1].X - leftTolerance) return null;
            if (assigned[index].Count == 0 && Math.Abs(word.X - columns[index].X) > leftTolerance) return null;
            if (assigned[index].Count > 0 && columns[index].Field is not null && word.X - right > height * 1.2) return null;
            assigned[index].Add(word.Text);
            right = word.Right;
        }
        string?[] cells = assigned.Select(cell => cell.Count == 0 ? null : string.Join(' ', cell)).ToArray();
        return cells.All(cell => cell is null || cell.Length <= Policy.MaxCandidateValue) &&
            cells.Sum(cell => cell?.Length ?? 0) <= Policy.MaxOcrCandidateTableLine ? cells : null;
    }

    /// <summary>Check whether a cell actually provides a usable row anchor; aliases like Item require a digit.</summary>
    internal static bool IsDataAnchor(OcrGeometryColumn column, string? cell) =>
        OcrTableCandidates.IsAnchor(column.Field) && cell is not null && CandidateValues.IsIdentity(cell) &&
        (!column.GeometryAlias || cell.Any(char.IsAsciiDigit)) && !OcrTableCandidates.IsNonRecord(cell);

    /// <summary>Keep a specific HS precision claim unresolved when the literal value does not have that many digits.</summary>
    internal static bool HasExpectedPrecision(OcrGeometryColumn column, string raw) =>
        column.Field != CandidateFields.SuggestedHs || !column.Heading.Any(text => HsBasis(text) is not null) ||
        raw.Count(char.IsAsciiDigit) == Policy.ProductHsDigits;

    /// <summary>Detect plausible anchors in a prospective continuation so it cannot absorb an actual data row.</summary>
    private static bool HasDataAnchor(OcrGeometryColumn[] columns, string?[] cells) =>
        columns.Where((column, index) => IsDataAnchor(column, cells[index]) &&
            CreateColumn(column.X, string.Join(' ', column.Heading), cells[index]!).Field != column.Field).Any();

    /// <summary>Split one heading band at clear horizontal whitespace, not at mere word boundaries.</summary>
    internal static List<(double X, string Text)> HeaderCells(OcrGeometryLine line, double height)
    {
        List<(double X, string Text)> cells = [];
        List<string> words = [];
        double left = 0, right = 0;
        foreach (var word in line.Words)
        {
            bool rule = IsVerticalRule(word);
            if (!rule && word.X < right - height * 0.15) return [];
            if (words.Count > 0 && (rule || word.X - right > height * 0.8))
            {
                cells.Add((left, string.Join(' ', words)));
                words.Clear();
            }
            if (rule) continue;
            if (words.Count == 0) left = word.X;
            words.Add(word.Text);
            right = word.Right;
        }
        if (words.Count > 0) cells.Add((left, string.Join(' ', words)));
        return cells;
    }

    /// <summary>Treat a standalone tall pipe box as a drawn column separator, never as literal cell content.</summary>
    private static bool IsVerticalRule(OcrGeometryWord word) =>
        word.Text is ['|'] && word.Height >= word.Width * 2;

    /// <summary>Match a whole heading, preserving its literal fragments and isolating geometry-only aliases from legacy OCR.</summary>
    internal static OcrGeometryColumn CreateColumn(double x, params string[] heading)
    {
        var combined = string.Join(' ', heading);
        if (combined.Length <= Policy.MaxCandidateHeading)
        {
            if (OcrTableCandidates.Heading(combined) is { } field && OcrTableCandidates.IsTableField(field))
                return new(x, field, heading, false);
            if (PartAlias.IsMatch(combined)) return new(x, CandidateFields.PartId, heading, true);
            if (HsAlias.IsMatch(combined) || HsBasis(combined) is { } hs &&
                (HsAlias.IsMatch(hs) || OcrTableCandidates.Heading(hs) == CandidateFields.SuggestedHs))
                return new(x, CandidateFields.SuggestedHs, heading, true);
        }
        return new(x, null, heading, false);
    }

    /// <summary>Return the exact heading before a recognized parenthesized HS precision, if one ends the text.</summary>
    private static string? HsBasis(string text)
    {
        int qualifier = text.LastIndexOf('(');
        return qualifier >= 0 && HsDetail.IsMatch(text[qualifier..]) ? text[..qualifier].TrimEnd() : null;
    }
}
