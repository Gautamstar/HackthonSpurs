using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read only bounded explicitly labelled or structurally delimited additions to the legacy OCR projection.</summary>
internal static class OcrEvidenceExtensions
{
    /// <summary>Append independent table rows and metadata for one stored page fragment, honoring cancellation and output bounds.</summary>
    internal static OcrTranscriptSupport Read(CandidateProjectionBuffer destination, CandidateLocator locator, int fragmentOrdinal,
        string text, CancellationToken ct, bool structuredTables)
    {
        var table = new OcrTableCandidates(locator, fragmentOrdinal, structuredTables);
        using var lines = new StringReader(text);
        int lineNumber = 0;
        bool titleEligible = locator.Page == 1;
        bool preamble = fragmentOrdinal == 1 && locator.Page == 1;
        int firstHeader = 0;
        bool hasRows = false;
        List<int> headers = [];
        Dictionary<int, int> metadataLines = [];
        while (lines.ReadLine() is { } line)
        {
            ct.ThrowIfCancellationRequested();
            lineNumber++;
            bool delimited = line.Contains('|') || line.Contains('\t');
            if (table.ReadLine(line, lineNumber, out var row))
            {
                if (preamble) firstHeader = lineNumber;
                if (table.HeaderLine == lineNumber) headers.Add(lineNumber);
                hasRows |= row.Count != 0;
                destination.Add(row);
            }
            else if (line.Length <= Policy.MaxOcrCandidateTableLine && !delimited)
            {
                var metadata = ReadMetadata(locator, line, titleEligible);
                foreach (int ordinal in Enumerable.Range(destination.Assertions.Count, metadata.Count))
                    metadataLines.Add(ordinal, lineNumber);
                destination.Add(metadata);
            }
            if (delimited) preamble = false;
            if (!string.IsNullOrWhiteSpace(line)) titleEligible = false;
        }
        return new(firstHeader, headers, metadataLines, hasRows);
    }

    /// <summary>Read whole semicolon-separated assignments or the first exact title; cite each literal source segment.</summary>
    private static List<CandidateAssertion> ReadMetadata(CandidateLocator locator, string line, bool titleEligible)
    {
        List<CandidateAssertion> assertions = [];
        foreach (string segment in line.Split(';'))
        {
            var assignment = segment.AsSpan().Trim();
            var separator = assignment.IndexOfAny(':', '=');
            if (separator > 0 && separator <= Policy.MaxCandidateHeading &&
                CandidateMetadata.Field(assignment[..separator].TrimEnd().ToString()) is { } field)
            {
                var raw = assignment[(separator + 1)..].TrimStart();
                if (raw.Length is > 0 and <= Policy.MaxCandidateValue)
                    assertions.Add(CandidateValues.Create(field, raw.ToString(), [new(locator, assignment.ToString())]));
            }
        }
        if (assertions.Count == 0 && titleEligible && line.Trim() is { Length: > 0 and <= Policy.MaxCandidateHeading } title &&
            CandidateMetadata.IsHistoricalTitle(title))
            assertions.Add(CandidateValues.Create(CandidateFields.DocumentType, title, [new(locator, line)]));
        CandidateConflicts.Mark(assertions);
        return assertions;
    }
}
