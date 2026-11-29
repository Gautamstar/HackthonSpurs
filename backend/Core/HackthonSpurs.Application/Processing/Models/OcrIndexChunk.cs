namespace HackthonSpurs.Application.Processing;

public sealed record OcrIndexChunk(int Page, string Locator, string Text);
