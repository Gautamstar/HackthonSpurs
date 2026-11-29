namespace HackthonSpurs.Application.Queries;

/// <summary>A top-to-bottom visual band containing OCR word boxes in left-to-right order.</summary>
internal sealed record OcrGeometryLine(int Number, double CenterY, OcrGeometryWord[] Words);
