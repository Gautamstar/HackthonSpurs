namespace HackthonSpurs.Application.Queries;

/// <summary>Identify a single original data row under one contiguous native workbook header block.</summary>
/// <param name="Sheet">Exact visible sheet name.</param>
/// <param name="HeaderRow">One-based worksheet row containing the block headings.</param>
/// <param name="FirstColumn">One-based first worksheet column of the contiguous header block.</param>
/// <param name="Row">One-based worksheet row of the asserted value.</param>
internal sealed record CandidateWorkbookRowContext(string Sheet, int HeaderRow, int FirstColumn, int Row);
