using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Bind legacy evidence to the current projection by physical source, never by a proposed identity alone.</summary>
internal static class ApplicabilityProvenance
{
    /// <summary>Match each immutable saved assertion to row and prove that at least one anchor value is present.</summary>
    internal static bool Matches(ApplicabilityRow row, ProductSourceLocation? location,
        IReadOnlyList<CandidateAssertion> assertions)
    {
        var actual = row.Reference.Locator;
        if (location is null || assertions.Count == 0 || !assertions.Any(a => OcrTableCandidates.IsAnchor(a.Field))) return false;
        if (actual.Kind == Wire.Cells && location.Sheet == actual.Sheet && location.Row == actual.Row)
        {
            var observed = row.Fields.SelectMany(field => field.Evidence)
                .Where(e => e.Locator.Kind == Wire.Cells && e.Locator.Row == actual.Row).ToArray();
            return assertions.All(assertion => assertion.Evidence.Any(legacy =>
                legacy.Locator.Kind == Wire.Cells && observed.Any(e => EqualCell(e, legacy))));
        }
        return actual.Kind == Wire.Page && location.Page == actual.Page && location.FragmentOrdinal == actual.Fragment &&
            location.RowLine == (location.Geometry ? actual.Row : actual.Line) &&
            assertions.All(assertion => assertion.RowContext is { } context &&
                context.Page == location.Page && context.FragmentOrdinal == location.FragmentOrdinal &&
                context.HeaderLine == location.HeaderLine && context.RowLine == location.RowLine &&
                context.Geometry == location.Geometry);
    }

    /// <summary>Match stored cell position and literal excerpt without using corrected or guessed business values.</summary>
    private static bool EqualCell(ObservationEvidence actual, CandidateEvidence legacy) =>
        actual.Locator.Sheet == legacy.Locator.Sheet && actual.Locator.Range == legacy.Locator.Range &&
        actual.Excerpt == legacy.Excerpt;
}
