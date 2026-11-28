namespace HackthonSpurs.Application.Queries;

/// <summary>Identify one observed OCR data line under an explicit heading, not a physical page region.</summary>
/// <param name="Page">One-based page of the original document.</param>
/// <param name="FragmentOrdinal">One-based fragment ordinal in the stored reading.</param>
/// <param name="HeaderLine">One-based heading line in that exact stored transcript.</param>
/// <param name="RowLine">One-based data line in that exact stored transcript.</param>
public sealed record CandidateRowContext(int Page, int FragmentOrdinal, int HeaderLine, int RowLine);
