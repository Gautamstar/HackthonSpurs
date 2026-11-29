namespace HackthonSpurs.Worker.Ocr.Pdf;

/// <summary>A literal OCR word and its rectangle in display-oriented page pixels, measured from the top left.</summary>
/// <param name="Text">Unchanged token from the local OCR engine.</param>
/// <param name="X">Left edge in pixels.</param>
/// <param name="Y">Top edge in pixels.</param>
/// <param name="Width">Positive horizontal extent in pixels.</param>
/// <param name="Height">Positive vertical extent in pixels.</param>
internal sealed record PdfWord(string Text, int X, int Y, int Width, int Height);
