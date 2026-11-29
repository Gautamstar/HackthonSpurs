using System.Buffers.Text;
using System.Text;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Ocr.Rendering;

namespace HackthonSpurs.Worker.Ocr.Pdf;

/// <summary>Validate Poppler grayscale output and normalize its pixels without touching page geometry.</summary>
internal static class GrayRaster
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes(RenderSettings.PgmMagic);

    /// <summary>Verify and normalize the bounded PGM at path, returning its unchanged dimensions within ct.</summary>
    internal static async Task<(int Width, int Height)> NormalizeAsync(string path, CancellationToken ct)
    {
        if (new FileInfo(path).Length > Policy.MaxOptimizePixels + Policy.StreamBuffer)
            throw Invalid();
        var bytes = await File.ReadAllBytesAsync(path, ct);
        var (width, height, offset) = ReadHeader(bytes);
        if (DarkHeaderBands.Normalize(bytes.AsSpan(offset), width, height, ct))
            await File.WriteAllBytesAsync(path, bytes, ct);
        return (width, height);
    }

    /// <summary>Parse the fixed Poppler P5 raster header in bytes without consuming the first binary pixel.</summary>
    internal static (int Width, int Height, int Offset) ReadHeader(ReadOnlySpan<byte> bytes)
    {
        if (!bytes.StartsWith(Magic) || bytes.Length <= Magic.Length || bytes[Magic.Length] != '\n')
            throw Invalid();
        int position = Magic.Length + 1;
        int width = ReadInteger(bytes, ref position), height = ReadInteger(bytes, ref position);
        int shades = ReadInteger(bytes, ref position);
        long pixels = (long)width * height;
        if (width <= 0 || height <= 0 || shades != byte.MaxValue || pixels > Policy.MaxOptimizePixels ||
            position >= bytes.Length || bytes[position++] != '\n' || pixels != bytes.Length - position)
            throw Invalid();
        return (width, height, position);
    }

    /// <summary>Read a decimal number in the ASCII header and advance position to its trailing separator.</summary>
    private static int ReadInteger(ReadOnlySpan<byte> bytes, ref int position)
    {
        while (position < bytes.Length && bytes[position] is (byte)' ' or (byte)'\n') position++;
        if (!Utf8Parser.TryParse(bytes[position..], out int value, out int consumed)) throw Invalid();
        position += consumed;
        return value;
    }

    /// <summary>Return a content-free failure for an invalid or oversized rendered raster.</summary>
    private static RenderFailure Invalid() => new(Errors.DocumentNotRenderable.Code);
}
