namespace HackthonSpurs.Application.Queries;

/// <summary>Locate an OCR table heading in exactly one fragment and one coordinate space.</summary>
internal sealed record CandidateOcrHeader(int Page, int FragmentOrdinal, int HeaderLine, bool Geometry)
{
    /// <summary>Check whether the physical or literal row was projected under this exact heading.</summary>
    internal bool Contains(CandidateRowContext row) => Page == row.Page && FragmentOrdinal == row.FragmentOrdinal &&
        HeaderLine == row.HeaderLine && Geometry == row.Geometry;
}
