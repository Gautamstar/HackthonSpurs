using HackthonSpurs.Worker.Ocr.Pdf;
using HackthonSpurs.Worker.Ocr.Rendering;

namespace HackthonSpurs.Worker.Tests;

internal static class GrayRasterChecks
{
    /// <summary>Verify raster extent checks and narrow inversion without moving source pixels or touching ordinary text.</summary>
    internal static void Run()
    {
        const int width = 160, height = 320;
        Span<byte> pixels = new byte[width * height];
        pixels.Fill(255);
        for (int y = 20; y < 38; y++) pixels.Slice(y * width + 12, 136).Fill(51);
        for (int y = 24; y < 31; y++)
        {
            pixels.Slice(y * width + 20, 12).Fill(255);
            pixels.Slice(y * width + 114, 16).Fill(255);
        }
        // Wide dark rule and tall dark shape do not resemble a reverse-text heading.
        pixels.Slice(110 * width + 12, 136).Fill(51);
        for (int y = 160; y < 220; y++) pixels.Slice(y * width + 12, 136).Fill(51);
        for (int y = 175; y < 190; y++) pixels.Slice(y * width + 20, 12).Fill(255);
        pixels[102 * width + 40] = 0;
        byte[] original = pixels.ToArray();
        if (!DarkHeaderBands.Normalize(pixels, width, height, default)) throw new Exception("Expected an inverted heading.");
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                byte expected = y is >= 20 and < 38 && x is >= 12 and < 148
                    ? (byte)(original[index] == 51 ? 255 : 0) : original[index];
                if (pixels[index] != expected) throw new Exception("Inversion translated or modified unsupported pixels.");
            }

        var raw = "P5\n2 2\n255\n\nXYZ"u8;
        if (GrayRaster.ReadHeader(raw) != (2, 2, 11)) throw new Exception("Raster header consumed a pixel.");
        try { GrayRaster.ReadHeader(raw[..^1]); }
        catch (RenderFailure ex) when (ex.Message == "document_not_renderable")
        {
            Console.WriteLine("PASS: bounded grayscale raster and coordinate-preserving reverse-text normalization.");
            return;
        }
        throw new Exception("Truncated PGM should not reach OCR.");
    }
}
