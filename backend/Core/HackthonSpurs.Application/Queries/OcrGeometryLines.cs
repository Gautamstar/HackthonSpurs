using System.Text.Json;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read only bounded word boxes and arrange them in deterministic visual bands.</summary>
internal static class OcrGeometryLines
{
    /// <summary>Validate one fragment's optional words, returning its bands and median word height in pixels.</summary>
    internal static (List<OcrGeometryLine> Lines, double Height)? Read(JsonElement fragment, CancellationToken ct)
    {
        if (!fragment.TryGetProperty(WireFields.Words, out var words) || words.ValueKind != JsonValueKind.Array ||
            words.GetArrayLength() == 0) return null;
        if (words.GetArrayLength() > Policy.MaxOcrWordsPerPage) throw new CandidateProjectionLimitException();

        List<OcrGeometryWord> boxes = [];
        foreach (var word in words.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            if (ReadWord(word) is not { } box) return null;
            boxes.Add(box);
        }
        double height = boxes.Select(box => box.Height).Order().ElementAt(boxes.Count / 2);
        List<OcrGeometryLine> lines = [];
        List<OcrGeometryWord> band = [];
        foreach (var box in boxes.OrderBy(box => box.CenterY))
        {
            ct.ThrowIfCancellationRequested();
            if (band.Count > 0 && box.CenterY - band[0].CenterY > height * 0.55)
            {
                lines.Add(CreateLine(lines.Count + 1, band));
                band.Clear();
            }
            band.Add(box);
        }
        if (band.Count > 0) lines.Add(CreateLine(lines.Count + 1, band));
        return (lines, height);
    }

    /// <summary>Read one raw token with numeric finite dimensions; never estimate a missing or damaged box.</summary>
    private static OcrGeometryWord? ReadWord(JsonElement word)
    {
        if (word.ValueKind != JsonValueKind.Object ||
            !word.TryGetProperty(WireFields.Text, out var token) || token.ValueKind != JsonValueKind.String ||
            token.GetString() is not { Length: > 0 and <= Policy.MaxCandidateValue } text ||
            text.Trim() != text || text.Any(char.IsControl) ||
            !TryCoordinate(word, WireFields.X, out var x) || !TryCoordinate(word, WireFields.Y, out var y) ||
            !TryCoordinate(word, WireFields.Width, out var width) || !TryCoordinate(word, WireFields.Height, out var height) ||
            width <= 0 || height <= 0 || x + width > Policy.MaxOcrGeometryCoordinate || y + height > Policy.MaxOcrGeometryCoordinate)
            return null;
        return new(text, x, y, width, height);
    }

    /// <summary>Accept a finite nonnegative render coordinate for the named property of one word.</summary>
    private static bool TryCoordinate(JsonElement word, string field, out double result)
    {
        result = 0;
        return word.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out result) && double.IsFinite(result) && result >= 0;
    }

    /// <summary>Create the given ordinal band with deterministic ordering even when boxes share coordinates.</summary>
    private static OcrGeometryLine CreateLine(int number, List<OcrGeometryWord> band) =>
        new(number, band[0].CenterY, band.OrderBy(box => box.X).ThenBy(box => box.Right)
            .ThenBy(box => box.Y).ThenBy(box => box.Height).ThenBy(box => box.Text, StringComparer.Ordinal).ToArray());
}
