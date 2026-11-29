namespace HackthonSpurs.Application.Queries;

/// <summary>A literal OCR token and its validated bounding box in render pixels.</summary>
internal sealed record OcrGeometryWord(string Text, double X, double Y, double Width, double Height)
{
    internal double Right => X + Width;
    internal double CenterY => Y + Height / 2;
}
