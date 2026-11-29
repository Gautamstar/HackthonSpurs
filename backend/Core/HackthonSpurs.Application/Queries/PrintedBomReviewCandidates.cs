using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read reviewable printed BOM identities from the same observed component profile, without deciding a corrected value.</summary>
internal static class PrintedBomReviewCandidates
{
    /// <summary>Append exact scoped part candidates to prior without moving existing assertion ordinals or rewriting the reading.</summary>
    internal static CandidateProjection Extend(CandidateProjection prior, JsonElement fragments, CancellationToken ct)
    {
        if (prior.ExtensionOmitted || fragments.GetArrayLength() != 1 || Text(fragments[0]) is not { } text ||
            !PublishedPrintedBomObservations.HasBomTitle(text)) return prior;
        CandidateProjectionBuffer added = new();
        var occupied = prior.Assertions.Where(assertion => assertion.Field == CandidateFields.PartId &&
            assertion.RowContext is { Page: 1, FragmentOrdinal: 1, Geometry: false })
            .Select(assertion => assertion.RowContext!.RowLine).ToHashSet();
        try
        {
            foreach (var row in PrintedBomTranscript.CompleteRows(text, ct))
            {
                if (row.Headers.Length != 5 || occupied.Contains(row.RowLine)) continue;
                var (_, headings, values) = PrintedBomTranscript.CellsAt(row);
                if (PublishedPrintedBomObservations.ComponentFields(headings, values) is not [{ Literal: { } code }, ..]) continue;
                var page = new CandidateLocator(Wire.Page, Page: 1);
                CandidateEvidence[] evidence = [new(page, row.RowText), new(page, row.HeaderText)];
                var identity = new CandidateRowContext(1, 1, row.HeaderLine, row.RowLine);
                added.Add([CandidateValues.Create(CandidateFields.PartId, code, evidence) with { RowContext = identity }]);
            }
            if (added.Assertions.Count == 0) return prior;
            CandidateProjectionBuffer combined = new();
            combined.Add(prior.Assertions);
            return combined.TryAppend(added) ? prior with { Assertions = combined.Assertions } : prior with { ExtensionOmitted = true };
        }
        catch (CandidateProjectionLimitException) { return prior with { ExtensionOmitted = true }; }
    }

    /// <summary>Require the saved first page of a transcript, not another page, method, or competing word geometry.</summary>
    private static string? Text(JsonElement fragment)
    {
        var locator = fragment.GetProperty(WireFields.Locator);
        if (locator.GetProperty(WireFields.Kind).GetString() != Wire.Page || locator.GetProperty(Wire.Page).GetInt32() != 1 ||
            fragment.GetProperty(WireFields.Method).GetString() != Wire.Ocr ||
            fragment.TryGetProperty(WireFields.Words, out var words) &&
                (words.ValueKind != JsonValueKind.Array || words.GetArrayLength() > 0)) return null;
        return fragment.GetProperty(WireFields.Text).GetString() is { Length: > 0 and <= Policy.MaxTranscriptLength } text ? text : null;
    }
}
