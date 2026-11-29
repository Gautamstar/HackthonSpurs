using System.Text.Json;
using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Project literal labels first, then independently supported OCR table layouts.</summary>
internal static class OcrCandidateRules
{
    /// <summary>Inspect only bounded page fragments; leave legacy CSV and printed/native cell interpretations to their owners.</summary>
    internal static CandidateProjection Project(Guid id, JsonElement fragments, CancellationToken ct, bool structuredTables)
    {
        CandidateProjectionBuffer buffer = new();
        CandidateProjectionBuffer? extension = new();
        CandidateProjectionBuffer? geometry = new();
        OcrCertificateCandidates? certificates = new();
        int fragmentOrdinal = 0;
        foreach (var fragment in fragments.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            fragmentOrdinal++;
            if (fragment.GetProperty(WireFields.Method).GetString() != Wire.Ocr) continue;
            var location = fragment.GetProperty(WireFields.Locator);
            if (location.GetProperty(WireFields.Kind).GetString() != Wire.Page ||
                !location.GetProperty(Wire.Page).TryGetInt32(out var page) || page is < 1 or > Policy.MaxPages ||
                fragment.GetProperty(WireFields.Text).GetString() is not { Length: > 0 and <= Policy.MaxTranscriptLength } text)
                continue;

            var locator = new CandidateLocator(Wire.Page, Page: page);
            using var lines = new StringReader(text);
            while (lines.ReadLine() is { } line)
            {
                ct.ThrowIfCancellationRequested();
                buffer.Add(ReadLine(locator, line));
            }
            if (extension is not null)
            {
                try
                {
                    var transcript = OcrEvidenceExtensions.Read(extension, locator, fragmentOrdinal, text, ct, structuredTables);
                    IReadOnlyList<OcrGeometryLine>? visual = null;
                    IReadOnlyList<int> visualHeaders = [];
                    if (geometry is not null && !transcript.HasRows)
                    {
                        try
                        {
                            if (OcrGeometryLines.Read(fragment, ct) is { } layout)
                            {
                                visual = layout.Lines;
                                visualHeaders = OcrGeometryCandidates.Read(geometry, locator, fragmentOrdinal,
                                    visual, layout.Height, ct);
                            }
                        }
                        catch (CandidateProjectionLimitException) { geometry = null; }
                    }
                    if (certificates is not null)
                    {
                        try { certificates.Read(extension, locator, fragmentOrdinal, text, transcript, visual, visualHeaders, ct, structuredTables); }
                        catch (CandidateProjectionLimitException) { certificates = null; }
                    }
                }
                catch (CandidateProjectionLimitException) { extension = null; }
            }
        }
        int legacyCount = buffer.Assertions.Count;
        bool omitted = extension is null || !buffer.TryAppend(extension);
        bool geometryOmitted = !omitted && (geometry is null || !buffer.TryAppend(geometry));
        int certificateBase = buffer.Assertions.Count;
        bool certificateOmitted = !omitted && !geometryOmitted &&
            (certificates is null || !buffer.TryAppend(certificates.Buffer));
        var projection = new CandidateProjection(id, CandidateLexicon.Version, buffer.Assertions)
        {
            ExtensionOmitted = omitted || geometryOmitted || certificateOmitted
        };
        return projection.ExtensionOmitted || certificates is null ? projection : projection with
        {
            OcrHeaderSupport = certificates.Headers(legacyCount, certificateBase),
            OcrCertificateTypes = certificates.Types(legacyCount, certificateBase)
        };
    }

    /// <summary>Read explicit assignments on this line only, appending all usable or explicitly unresolved assertions.</summary>
    internal static List<CandidateAssertion> ReadLine(CandidateLocator locator, string line)
    {
        List<CandidateAssertion> assertions = [];
        foreach (var segment in line.Split(';', '|', '\t')) ReadSegment(locator, segment.TrimStart(), assertions);
        CandidateConflicts.Mark(assertions);
        return assertions;
    }

    /// <summary>Read an independently delimited assignment segment or a tightly labelled inline series.</summary>
    private static void ReadSegment(CandidateLocator locator, string segment, List<CandidateAssertion> assertions)
    {
        var start = CandidateLabels.Ocr.Match(segment);
        if (!start.Success || start.Index != 0 || Field(start) is not { } field || field == CandidateLexicon.Address) return;

        for (var next = start.NextMatch(); next.Success; next = next.NextMatch())
        {
            var current = ReadAssertion(locator, segment, start, next.Index, field);
            if (field == CandidateFields.Supplier || current?.NormalizedValue is null || !IsCompactLabel(segment, next)) continue;
            assertions.Add(current);
            if (Field(next) is not { } nextField || nextField == CandidateLexicon.Address) return;
            (start, field) = (next, nextField);
        }
        if (ReadAssertion(locator, segment, start, segment.Length, field) is { } last) assertions.Add(last);
    }

    /// <summary>Assign a bounded literal suffix to its explicit label and cite the exact matching substring.</summary>
    private static CandidateAssertion? ReadAssertion(CandidateLocator locator, string line, Match label, int end, string field)
    {
        int begin = label.Index + label.Length;
        if (end < begin) return null;
        var value = line.AsSpan(begin, end - begin).TrimEnd();
        if (value.Length is 0 or > Policy.MaxCandidateValue) return null;
        var raw = value.ToString();
        var excerpt = line.Substring(label.Index, begin - label.Index + raw.Length);
        var assertion = CandidateValues.Create(field, raw, [new(locator, excerpt)]);
        return HasAssignmentDelimiter(label) ||
            (assertion.NormalizedValue is not null && HasDefensibleBareValue(field, raw)) ||
            CandidateValues.HasAbstainingValue(field, raw) ? assertion : null;
    }

    /// <summary>Read the canonical field of the label group, not the label text as a value.</summary>
    private static string? Field(Match match) => CandidateLabels.Field(match.Groups[1].Value);

    /// <summary>Distinguish an explicit assignment delimiter from whitespace inside or after the label.</summary>
    private static bool HasAssignmentDelimiter(Match label) => label.Value.Contains(':') || label.Value.Contains('=');

    /// <summary>Require an unpunctuated value to have explicit measurement, origin, code or identifier syntax, not free text.</summary>
    private static bool HasDefensibleBareValue(string field, string value) => field != CandidateFields.Supplier &&
        (field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin || value.Any(char.IsAsciiDigit));

    /// <summary>Allow a new adjacent key only if punctuated or written as a compact uppercase label.</summary>
    private static bool IsCompactLabel(string line, Match label) =>
        HasAssignmentDelimiter(label) ||
        !line.AsSpan(label.Index, label.Groups[1].Length).ContainsAnyInRange('a', 'z');
}
