using System.Globalization;
using System.Text;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Documents.Storage;

/// <summary>Recognize the bounded PDF file envelope without interpreting objects, pages or encryption.</summary>
internal static class PdfEnvelope
{
    private static readonly byte[] Header = Encoding.ASCII.GetBytes(FileFormat.PdfHeader);
    private static readonly byte[] End = Encoding.ASCII.GetBytes(FileFormat.PdfEnd);
    private static readonly byte[] CrossReference = Encoding.ASCII.GetBytes(FileFormat.PdfStartReference);

    /// <summary>Match a PDF signature in the bytes already read into prefix.</summary>
    internal static bool Signature(ReadOnlySpan<byte> prefix) => prefix.StartsWith(Header);

    /// <summary>Check a versioned prefix and final cross-reference pointer in a bounded suffix of input.</summary>
    internal static bool IsComplete(Stream input, ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length != 8 || !char.IsAsciiDigit((char)prefix[5]) || prefix[6] != '.' ||
            !char.IsAsciiDigit((char)prefix[7])) return false;
        Span<byte> tail = stackalloc byte[(int)Math.Min(input.Length, Policy.PdfTailBytes)];
        input.Position = input.Length - tail.Length;
        input.ReadExactly(tail);
        var final = Trim(tail);
        if (!final.EndsWith(End)) return false;
        var marker = final.LastIndexOf(CrossReference);
        if (marker < 0) return false;
        var pointer = Trim(final[(marker + CrossReference.Length)..^End.Length]);
        return long.TryParse(pointer, NumberStyles.None, CultureInfo.InvariantCulture, out var offset) &&
            offset >= prefix.Length && offset < input.Length - tail.Length + tail.LastIndexOf(CrossReference);
    }

    /// <summary>Trim PDF whitespace bytes from either end of framing bytes.</summary>
    private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty && IsSpace(bytes[0])) bytes = bytes[1..];
        while (!bytes.IsEmpty && IsSpace(bytes[^1])) bytes = bytes[..^1];
        return bytes;
    }

    /// <summary>Recognize whitespace byte values defined by the PDF lexical grammar.</summary>
    private static bool IsSpace(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
}
