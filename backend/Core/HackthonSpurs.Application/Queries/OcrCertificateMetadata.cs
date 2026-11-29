using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Recognize explicit certification titles and validity endpoints without guessing dates from accompanying reference or issue data.</summary>
internal static class OcrCertificateMetadata
{
    private static readonly Regex Title = CandidateLabels.Whole(
        CandidateLexicon.OriginCertificateTitle.Replace(" ", CandidateLexicon.LabelSpace));
    private static readonly Regex BlanketPeriod = CandidateLabels.Whole(
        CandidateLexicon.BlanketValidityPeriod.Replace(" ", CandidateLexicon.LabelSpace));

    /// <summary>Project literal certification metadata from one bounded transcript line without duplicating an existing title.</summary>
    internal static List<CandidateAssertion> Read(CandidateLocator locator, string line, bool alreadyHasTitle)
    {
        List<CandidateAssertion> result = [];
        if (line.Length is 0 or > Policy.MaxOcrCandidateTableLine) return result;
        var trimmed = line.Trim();
        if (trimmed.Length <= Policy.MaxCandidateHeading)
        {
            var title = Title.Match(trimmed);
            if (title.Success)
            {
                if (!alreadyHasTitle)
                    result.Add(new(CandidateFields.DocumentType, title.Groups[1].Value, ProductWire.OriginCertificate,
                        null, CandidateLexicon.Candidate, [new(locator, line)]));
                return result;
            }
            var period = BlanketPeriod.Match(trimmed);
            if (period.Success)
            {
                result.Add(CandidateValues.Create(CandidateFields.ValidFrom, period.Groups[1].Value, [new(locator, line)]));
                result.Add(CandidateValues.Create(CandidateFields.ValidTo, period.Groups[2].Value, [new(locator, line)]));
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
