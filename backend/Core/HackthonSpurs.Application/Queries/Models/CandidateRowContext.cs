using System.Text.Json.Serialization;

namespace HackthonSpurs.Application.Queries;

/// <summary>Identify one observed OCR data line under an explicit heading, not a physical page region.</summary>
/// <param name="Page">One-based page of the original document.</param>
/// <param name="FragmentOrdinal">One-based fragment ordinal in the stored reading.</param>
/// <param name="HeaderLine">One-based heading line in the transcript or top-to-bottom visual layout.</param>
/// <param name="RowLine">One-based data line in the same coordinate space as the heading.</param>
/// <param name="Geometry">True only for independently observed word geometry rather than literal transcript lines.</param>
public sealed record CandidateRowContext(int Page, int FragmentOrdinal, int HeaderLine, int RowLine,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Geometry = false);
