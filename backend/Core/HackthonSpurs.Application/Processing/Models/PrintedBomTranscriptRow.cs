namespace HackthonSpurs.Application.Processing;

/// <summary>Preserve the exact heading and data lines, physical ordinals and separated table cells from one stored transcript.</summary>
internal sealed record PrintedBomTranscriptRow(int HeaderLine, int RowLine, string HeaderText, string RowText,
    string[] Headers, string[] Values);
