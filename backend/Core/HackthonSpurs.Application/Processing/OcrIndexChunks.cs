using HackthonSpurs.Resources;
using System.Text.Json;

namespace HackthonSpurs.Application.Processing;

public static class OcrIndexChunks
{
    /// <summary>Split a validated reading into bounded excerpts without losing its original page locators.</summary>
    /// <param name="reading">Persisted reading JSON; never read original file bytes here.</param>
    /// <param name="id">Claimed document identifier expected in the reading.</param>
    public static IReadOnlyList<OcrIndexChunk>? Create(string reading, Guid id)
    {
        try
        {
            using var doc = JsonDocument.Parse(reading, new JsonDocumentOptions { MaxDepth = Policy.ReadingDepth });
            var root = doc.RootElement;
            var reader = root.GetProperty(WireFields.ReaderVersion).GetString();
            if (root.GetProperty(WireFields.DocumentId).GetGuid() != id || root.GetProperty(WireFields.Version).GetString() != Wire.Version ||
                reader is null)
                return null;
            if (reader == Wire.WorkbookVersion) return WorkbookChunks(root);
            if (!(reader.StartsWith(Wire.SpurPrefix, StringComparison.Ordinal) || reader.StartsWith(Wire.SpurTablePrefix, StringComparison.Ordinal)
                || reader == Wire.LocalPdfVersion))
                return null;
            List<OcrIndexChunk> chunks = [];
            int previousPage = 0;
            foreach (var fragment in root.GetProperty(WireFields.Fragments).EnumerateArray())
            {
                var locator = fragment.GetProperty(WireFields.Locator);
                if (fragment.GetProperty(WireFields.Method).GetString() != Wire.Ocr ||
                    locator.GetProperty(WireFields.Kind).GetString() != Wire.Page ||
                    !locator.GetProperty(Wire.Page).TryGetInt32(out int page) || page <= previousPage || page > Policy.MaxPages ||
                    fragment.GetProperty(WireFields.Text).GetString() is not { Length: > 0 and <= Policy.MaxTranscriptLength } text ||
                    string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
                    return null;
                previousPage = page;
                Split(text, page, Wire.Page, chunks);
            }
            return chunks;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Split one page into bounded Unicode-safe excerpts and omit whitespace-only slices.</summary>
    /// <param name="text">Transcribed text for this page.</param>
    /// <param name="page">Original one-based page number.</param>
    /// <param name="locator">Locator kind label stored with each chunk.</param>
    /// <param name="chunks">Destination to append page-ordered excerpts.</param>
    private static void Split(string text, int page, string locator, List<OcrIndexChunk> chunks)
    {
        for (int offset = 0; offset < text.Length;)
        {
            int length = Math.Min(text.Length - offset, Policy.EmbedInput);
            if (offset + length < text.Length && char.IsHighSurrogate(text[offset + length - 1])) length--;
            var part = text.AsSpan(offset, length).Trim();
            if (!part.IsEmpty) chunks.Add(new(page, locator, part.ToString()));
            offset += length;
        }
    }

    /// <summary>Group native workbook cells by sheet in tab order and chunk each sheet's address/value text.</summary>
    /// <param name="root">Validated workbook reading root element.</param>
    private static List<OcrIndexChunk>? WorkbookChunks(JsonElement root)
    {
        var sheets = new List<(string Name, List<string> Cells)>();
        foreach (var fragment in root.GetProperty(WireFields.Fragments).EnumerateArray())
        {
            var locator = fragment.GetProperty(WireFields.Locator);
            if (fragment.GetProperty(WireFields.Method).GetString() != Wire.Native ||
                locator.GetProperty(WireFields.Kind).GetString() != Wire.Cells ||
                locator.GetProperty(Wire.Sheet).GetString() is not { Length: > 0 and <= Policy.MaxWorkbookSheetName } sheet ||
                locator.GetProperty(CandidateLexicon.Range).GetString() is not { Length: > 0 and <= 16 } range ||
                fragment.GetProperty(WireFields.Text).GetString() is not { Length: > 0 and <= Policy.MaxWorkbookCellText } text ||
                string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
                return null;
            if (sheets.Count == 0 || sheets[^1].Name != sheet) sheets.Add((sheet, []));
            sheets[^1].Cells.Add(range + "=" + text);
        }
        List<OcrIndexChunk> chunks = [];
        for (int i = 0; i < sheets.Count; i++)
            Split(string.Join("; ", sheets[i].Cells), i + 1, Wire.Cells, chunks);
        return chunks.Count > 0 ? chunks : null;
    }
}
