namespace HackthonSpurs.Worker.Ocr.Pdf;

/// <summary>Transcript and optional word evidence recovered from one single-page TSV result.</summary>
/// <param name="Text">Words in OCR engine order, separated by the engine's line boundaries.</param>
/// <param name="Words">Observed word rectangles from the same pass, without any row attribution.</param>
internal sealed record PdfOcrPage(string Text, IReadOnlyList<PdfWord> Words);
