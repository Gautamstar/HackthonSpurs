using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Recognize explicit certification titles and validity endpoints without guessing dates from accompanying reference or issue data.</summary>
internal static class OcrCertificateMetadata
{
    private static readonly Regex PeriodHeading = CandidateLabels.Whole(CandidateLexicon.BlanketPeriodHeading.Replace(" ", CandidateLexicon.LabelSpace));
    private static readonly Regex BlanketPeriod = CandidateLabels.Whole(
        CandidateLexicon.BlanketValidityPeriod.Replace(" ", CandidateLexicon.LabelSpace));

    /// <summary>Project literal certification metadata from one bounded transcript line without duplicating an existing title.</summary>
    internal static List<CandidateAssertion> Read(CandidateLocator locator, string line, bool alreadyHasTitle, string? previous, bool structuredTables)
    {
        List<CandidateAssertion> result = [];
        if (line.Length is 0 or > Policy.MaxOcrCandidateTableLine) return result;
        var trimmed = line.Trim();
        if (trimmed.Length <= Policy.MaxCandidateHeading)
        {
            if (CandidateMetadata.CertificateTitleValue(trimmed) is { } title)
            {
                if (!alreadyHasTitle)
                    result.Add(CandidateValues.Create(CandidateFields.DocumentType, title, [new(locator, line)]));
                return result;
            }
            var period = BlanketPeriod.Match(trimmed);
            CandidateEvidence[] citation = [new(locator, line)];
            if (!period.Success && structuredTables && trimmed.Contains('|'))
            {
                var cells = trimmed.AsSpan();
                if (cells[0] == '|') cells = cells[1..];
                if (cells.Length > 0 && cells[^1] == '|') cells = cells[..^1];
                var split = cells.IndexOf('|');
                if (split > 0 && split == cells.LastIndexOf('|') && PeriodHeading.IsMatch(cells[..split].Trim()))
                    period = BlanketPeriod.Match(string.Concat(cells[..split].Trim(), " ", cells[(split + 1)..].Trim()));
            }
            if (!period.Success && previous is { Length: > 0 and <= Policy.MaxCandidateHeading } &&
                PeriodHeading.IsMatch(previous.Trim()))
            {
                period = BlanketPeriod.Match(string.Join(' ', previous.Trim(), trimmed));
                citation = [new(locator, previous), new(locator, line)];
            }
            if (period.Success)
            {
                result.Add(CandidateValues.Create(CandidateFields.ValidFrom, period.Groups[1].Value, citation));
                result.Add(CandidateValues.Create(CandidateFields.ValidTo, period.Groups[2].Value, citation));
                return result;
            }
        }
        if (line.Contains('|') || line.Contains('\t')) return result;
        foreach (var segment in line.Split(';'))
        {
            var assignment = segment.AsSpan().Trim();
            int separator = assignment.IndexOfAny(':', '=');
            if (separator <= 0 || separator > Policy.MaxCandidateHeading ||
                !CandidateMetadata.IsValidityStartLabel(assignment[..separator].TrimEnd().ToString())) continue;
            var raw = assignment[(separator + 1)..].TrimStart();
            if (raw.Length is > 0 and <= Policy.MaxCandidateValue)
                result.Add(CandidateValues.Create(CandidateFields.ValidFrom, raw.ToString(), [new(locator, assignment.ToString())]));
        }
        CandidateConflicts.Mark(result);
        return result;
    }
}
