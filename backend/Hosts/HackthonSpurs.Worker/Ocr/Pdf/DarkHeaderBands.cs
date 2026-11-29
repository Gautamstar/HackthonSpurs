using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Ocr.Pdf;

/// <summary>Normalize broad, shallow bands with a dense dark background before one local OCR pass.</summary>
internal static class DarkHeaderBands
{
    /// <summary>Normalize dark bands in pixels in place within ct, preserving the dimensions and every pixel position.</summary>
    internal static bool Normalize(Span<byte> pixels, int width, int height, CancellationToken ct)
    {
        int top = -1;
        bool changed = false;
        for (int y = 0; y <= height; y++)
        {
            ct.ThrowIfCancellationRequested();
            if (y < height && IsDarkRow(pixels.Slice(y * width, width)))
            {
                if (top < 0) top = y;
                continue;
            }
            if (top < 0) continue;
            int bandHeight = y - top;
            if (bandHeight >= Policy.LocalOcrBandMinHeight && bandHeight <= height / Policy.LocalOcrBandMaxHeightDivisor)
                changed |= NormalizeBand(pixels.Slice(top * width, bandHeight * width), width, bandHeight);
            top = -1;
        }
        return changed;
    }

    /// <summary>Check whether this row has enough near-dark pixels to be part of a header band.</summary>
    private static bool IsDarkRow(ReadOnlySpan<byte> row)
    {
        int count = 0;
        foreach (byte value in row)
            if (value <= Policy.LocalOcrBandMaxShade) count++;
        return count * 100 >= row.Length * Policy.LocalOcrBandMinRowDensityPercent;
    }

    /// <summary>Locate dense horizontal support inside band and invert only that rectangle in the width by height raster.</summary>
    private static bool NormalizeBand(Span<byte> band, int width, int height)
    {
        var counts = new int[width];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (band[y * width + x] <= Policy.LocalOcrBandMaxShade) counts[x]++;
        int left = 0, right = width - 1;
        while (left < width && counts[left] * 100 <= height * Policy.LocalOcrBandMinColumnDensityPercent) left++;
        while (right > left && counts[right] * 100 <= height * Policy.LocalOcrBandMinColumnDensityPercent) right--;
        if (right < left) return false;
        int length = right - left + 1;
        int area = length * height, dark = 0;
        for (int x = left; x <= right; x++) dark += counts[x];
        if (dark * 100L < area * (long)Policy.LocalOcrBandMinDensityPercent || dark == area) return false;

        for (int y = 0; y < height; y++)
        {
            var row = band.Slice(y * width + left, length);
            for (int x = 0; x < length; x++)
                row[x] = (byte)Math.Min(byte.MaxValue,
                    (byte.MaxValue - row[x]) * Policy.LocalOcrBandInversionGainPercent / 100);
        }
        return true;
    }
}
