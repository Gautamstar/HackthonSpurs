using HackthonSpurs.Resources;
using System.Text;

namespace HackthonSpurs.Documents.Storage;

public static class FileIdentification
{
    private const string Csv = Media.Csv;

    /// <summary>Determine an allowed media type from the staged bytes and processing mode.</summary>
    /// <param name="path">Private staged file path.</param>
    /// <param name="declared">Media type supplied by the uploader.</param>
    /// <param name="spur">Whether the SPUR image lane is selected.</param>
    public static string? Identify(string path, string declared, bool spur = false)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[8];
        var length = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        if (spur && (declared is Media.Png or Media.Jpeg or Media.Binary))
        {
            if (declared != Media.Jpeg && header[..length].StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10])) return Media.Png;
            if (declared != Media.Png && header[..length].StartsWith((ReadOnlySpan<byte>)[255, 216, 255])) return Media.Jpeg;
        }
        stream.Position = 0;
        string? actual;
        if (PdfEnvelope.Signature(header[..length]))
            actual = PdfEnvelope.IsComplete(stream, header[..length]) ? Media.Pdf : null;
        else if (header[..length].StartsWith("PK\x03\x04"u8))
            actual = OfficePackage.Identify(stream, spur);
        else if (spur && declared == Media.Plain)
            actual = IsPlainText(stream) ? declared : null;
        else
            actual = CsvSyntax.Read(stream, declared == Csv, default) ? Csv : null;
        return declared == Media.Binary || declared == actual ? actual : null;
    }

    /// <summary>Recognize UTF-8 printable text without treating it as a formula or markup.</summary>
    /// <param name="stream">Original positioned at its start.</param>
    private static bool IsPlainText(Stream stream)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        try
        {
            int c;
            while ((c = reader.Read()) >= 0)
                if (char.IsControl((char)c) && c is not ('\r' or '\n' or '\t' or '\f')) return false;
            return true;
        }
        catch (DecoderFallbackException) { return false; }
    }
}
