using HackthonSpurs.Worker.Ocr.Pdf;
using HackthonSpurs.Worker.Ocr.Rendering;

namespace HackthonSpurs.Worker.Tests;

internal static class TesseractChecks
{
    private const string Header = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext";
    private const string Page = "1\t1\t0\t0\t0\t0\t0\t0\t300\t150\t-1\t";
    private const string Word = "5\t1\t1\t1\t1\t1\t22\t14\t50\t9\t94.4\tMatière";

    /// <summary>Check literal Unicode, source line order, physical boxes, and strict blank/malformed TSV handling.</summary>
    internal static void Run()
    {
        var second = "5\t1\t1\t1\t1\t2\t78\t14\t50\t9\t91.2\tFin";
        var third = "5\t1\t2\t1\t1\t1\t144\t14\t111\t10\t13.0\tSame Band";
        var whitespaceOnly = "5\t1\t3\t1\t1\t1\t0\t0\t42\t4\t80.0\t \t ";
        var reading = TesseractTsv.Parse(string.Join('\n', Header, Page, Word, second, whitespaceOnly, third), 300, 150, default);
        if (reading.Text != "Matière Fin\nSame Band" || reading.Words.Count != 3 ||
            reading.Words[0] != new PdfWord("Matière", 22, 14, 50, 9) ||
            reading.Words[2] != new PdfWord("Same Band", 144, 14, 111, 10))
            throw new InvalidOperationException("OCR TSV lost source order, characters or original geometry.");
        var blank = TesseractTsv.Parse(string.Join('\n', Header, Page, ""), 300, 150, default);
        if (blank.Words.Count != 0 || blank.Text != "") throw new InvalidOperationException("Blank page invented evidence.");
        foreach (var malformed in new[] {
            string.Join('\n', Header, Page, Word.Replace("\t50\t9\t", "\t500\t9\t")),
            string.Join('\n', Header, Page, Word.Replace("\t22\t14\t", "\t-1\t14\t")),
            string.Join('\n', Header, Page, Word.Replace("Matière", "not\ta\ttoken")),
            string.Join('\n', Header, Page.Replace("\t300\t150\t", "\t301\t150\t"), Word),
            string.Join('\n', Header, Page, "5\t2" + Word[3..]),
            string.Join('\n', Header, Page, string.Join('\n', Enumerable.Repeat(Word, 4001))),
            string.Join('\n', Header, Page, new string('a', 524289))
        })
        {
            try { TesseractTsv.Parse(malformed, 300, 150, default); }
            catch (RenderFailure error) when (error.Message == "invalid_reader_result") { continue; }
            throw new InvalidOperationException("Malformed or excessive geometry reached the reading.");
        }
        Console.WriteLine("PASS: local PDF TSV preserves Unicode, reading order and pixel boxes, rejecting malformed/excess results.");
    }
}
