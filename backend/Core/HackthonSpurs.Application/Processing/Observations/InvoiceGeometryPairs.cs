using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recover invoice value columns only when the stored native word boxes agree with the cited text.</summary>
internal static class InvoiceGeometryPairs
{
    /// <summary>Map transcript line numbers to two observed cells, anchored by the supplier and buyer column headings.</summary>
    internal static Dictionary<int, (string Label, string Value)> Read(JsonElement source, string text, CancellationToken ct)
    {
        if (!text.Contains(InvoiceObservation.SupplierHeading, StringComparison.OrdinalIgnoreCase) ||
            !text.Contains(InvoiceObservation.BuyerHeading, StringComparison.OrdinalIgnoreCase) ||
            text.Length > InvoiceObservation.MaxLines * Policy.MaxOcrCandidateTableLine ||
            !source.TryGetProperty(WireFields.Words, out var words) || words.ValueKind != JsonValueKind.Array ||
            words.GetArrayLength() > Policy.MaxOcrWordsPerPage ||
            OcrGeometryLines.Read(source, ct) is not { } layout || layout.Lines.Count > InvoiceObservation.MaxLines) return [];
        var lines = text.ReplaceLineEndings().Split(Environment.NewLine).Select((s, i) => (Text: s.Trim(), Number: i + 1))
            .Where(v => v.Text.Length > 0).ToArray();
        if (lines.Length != layout.Lines.Count || lines.Where((v, i) =>
            !string.Equals(v.Text, string.Join(' ', layout.Lines[i].Words.Select(w => w.Text)), StringComparison.Ordinal)).Any()) return [];
        var bands = layout.Lines.Select(l => OcrGeometryColumns.HeaderCells(l, layout.Height)).ToArray();
        var heads = Enumerable.Range(0, bands.Length).Where(i => bands[i] is [var left, var right] &&
            string.Equals(left.Text, InvoiceObservation.SupplierHeading, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(right.Text, InvoiceObservation.BuyerHeading, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (heads.Length != 1 || heads[0] + 1 >= bands.Length) return [];
        int head = heads[0];
        var sections = InvoiceObservation.Sections.Split('|');
        if (head + 2 >= lines.Length || !sections.Contains(lines[head + 2].Text.TrimEnd(':'), StringComparer.OrdinalIgnoreCase)) return [];
        var start = bands[head];
        Dictionary<int, (string Label, string Value)> result = [];
        for (int i = head + 1; i < bands.Length; i++)
        {
            if (bands[i] is not [var left, var right] ||
                Math.Abs(left.X - start[0].X) > layout.Height * 2 ||
                Math.Abs(right.X - start[1].X) > layout.Height)
            {
                if (i == head + 2 || i == lines.Length - 1 && bands[i] is [_, var page] &&
                    page.Text == InvoiceObservation.SinglePageMark && page.X > start[1].X) continue;
                return [];
            }
            if (i == head + 1 && layout.Lines[i].CenterY - layout.Lines[head].CenterY >
                layout.Height * Policy.MaxOcrGeometryRowGapHeights) return [];
            result.Add(lines[i].Number, i == head + 1 ? (start[0].Text, left.Text) : (left.Text, right.Text));
        }
        return result;
    }
}
