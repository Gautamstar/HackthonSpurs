using System.Globalization;
using System.Text;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Ocr.Rendering;

namespace HackthonSpurs.Worker.Ocr.Pdf;

/// <summary>Read bounded TSV evidence from a single rendered physical page.</summary>
internal static class TesseractTsv
{
    /// <summary>Verify the TSV header and image dimensions, and preserve word text, engine line breaks and pixel boxes.</summary>
    /// <param name="tsv">Standard output of the fixed local Tesseract TSV command.</param>
    /// <param name="width">Width of the exact input raster in pixels.</param>
    /// <param name="height">Height of the exact input raster in pixels.</param>
    /// <param name="ct">Job cancellation signal.</param>
    internal static PdfOcrPage Parse(string tsv, int width, int height, CancellationToken ct)
    {
        using var lines = new StringReader(tsv);
        if (tsv.Length > Policy.MaxLocalOcrTsvCharacters || lines.ReadLine() != RenderSettings.TesseractTsvHeader ||
            lines.ReadLine() is not { } pageRow)
            throw Invalid();
        var page = pageRow.Split('\t', 12);
        if (page.Length != 12 || Number(page[0]) != 1 || Number(page[1]) != 1 ||
            Number(page[6]) != 0 || Number(page[7]) != 0 || Number(page[8]) != width || Number(page[9]) != height)
            throw Invalid();

        var words = new List<PdfWord>();
        var text = new StringBuilder();
        (int Block, int Paragraph, int Line)? lastLine = null;
        while (lines.ReadLine() is { } row)
        {
            ct.ThrowIfCancellationRequested();
            if (row.Length == 0) continue;
            var fields = row.Split('\t', 12);
            if (fields.Length != 12 || Number(fields[1]) != 1) throw Invalid();
            var level = Number(fields[0]);
            if (level is >= 2 and <= 4) continue;
            if (level != 5) throw Invalid();
            if (string.IsNullOrWhiteSpace(fields[11])) continue;
            if (fields[11].Any(char.IsControl)) throw Invalid();
            // Tesseract can emit multiple glyph groups in one word box. Never invent smaller rectangles.
            var token = fields[11].Trim();
            var sourceLine = (Number(fields[2]), Number(fields[3]), Number(fields[4]));
            int x = Number(fields[6]), y = Number(fields[7]), w = Number(fields[8]), h = Number(fields[9]);
            if (sourceLine.Item1 == 0 || sourceLine.Item2 == 0 || sourceLine.Item3 == 0 ||
                w <= 0 || h <= 0 || x > width - w || y > height - h ||
                words.Count >= Policy.MaxOcrWordsPerPage || text.Length + token.Length + 1 > Policy.MaxTranscriptLength)
                throw Invalid();
            if (lastLine.HasValue) text.Append(sourceLine == lastLine.Value ? ' ' : '\n');
            text.Append(token);
            words.Add(new(token, x, y, w, h));
            lastLine = sourceLine;
        }
        return new(text.ToString(), words);
    }

    /// <summary>Read a nonnegative decimal TSV field, or reject malformed geometry.</summary>
    private static int Number(string field) => int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
        ? n : throw Invalid();

    /// <summary>Report only the safe result failure code.</summary>
    private static RenderFailure Invalid() => new(Errors.InvalidReaderResult.Code);
}
