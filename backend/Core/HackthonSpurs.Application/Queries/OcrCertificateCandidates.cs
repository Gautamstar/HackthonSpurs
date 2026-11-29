using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Stage new OCR certificate observations after the historical projection and bind them to verified header scope.</summary>
internal sealed class OcrCertificateCandidates
{
    private readonly List<(OcrMetadataObservation Metadata, CandidateOcrHeader Header)> bindings = [];
    private readonly Dictionary<(int Page, int Fragment), OcrMetadataObservation[]> certificates = [];

    internal CandidateProjectionBuffer Buffer { get; } = new();

    /// <summary>Project metadata for a single page fragment; visual metadata must also have matching literal word bands.</summary>
    internal void Read(CandidateProjectionBuffer existing, CandidateLocator locator, int fragmentOrdinal, string text,
        OcrTranscriptSupport transcript, IReadOnlyList<OcrGeometryLine>? visual, IReadOnlyList<int> visualHeaders,
        CancellationToken ct, bool structuredTables)
    {
        var metadata = transcript.MetadataLines.Select(pair =>
            new OcrMetadataObservation(pair.Key, true, pair.Value, existing.Assertions[pair.Key])).ToList();
        var oldTitleLines = metadata.Where(IsCertificate).Select(item => item.Line).ToHashSet();
        List<string> sourceLines = [];
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            ct.ThrowIfCancellationRequested();
            sourceLines.Add(line);
            var previous = structuredTables && sourceLines.Count > 1 ? sourceLines[^2] : null;
            foreach (var assertion in OcrCertificateMetadata.Read(locator, line, oldTitleLines.Contains(sourceLines.Count), previous, structuredTables))
            {
                metadata.Add(new(Buffer.Assertions.Count, false, sourceLines.Count, assertion));
                Buffer.Add([assertion]);
            }
        }

        var known = metadata.Where(IsCertificate).ToArray();
        int page = locator.Page!.Value;
        if (known.Length > 0) certificates.Add((page, fragmentOrdinal), known);
        if (known.Length == 1 && (visual is not null || metadata.Any(item => !item.Existing)) && BindCertificate(metadata, known[0], page, fragmentOrdinal, sourceLines,
            transcript.Headers, visual, visualHeaders, ct)) return;

        // Preserve the preexisting first-table proof only for the historical literal layout and observations.
        if (transcript.LegacyHeaderLine <= 0 || known.Length > 1 ||
            known.Length == 1 && (!known[0].Existing || metadata.Any(item => !item.Existing))) return;
        Bind(metadata.Where(item => item.Line < transcript.LegacyHeaderLine),
            new(page, fragmentOrdinal, transcript.LegacyHeaderLine, false));
    }

    /// <summary>Associate original certificate metadata only with a single table, and only below its unique original type.</summary>
    private bool BindCertificate(List<OcrMetadataObservation> metadata, OcrMetadataObservation certificate, int page,
        int fragmentOrdinal, IReadOnlyList<string> sourceLines, IReadOnlyList<int> literalHeaders,
        IReadOnlyList<OcrGeometryLine>? visual, IReadOnlyList<int> visualHeaders, CancellationToken ct)
    {
        if (literalHeaders.Count == 1 && visual is null)
        {
            int heading = literalHeaders[0];
            return BindPreamble(metadata, certificate, new(page, fragmentOrdinal, heading, false), item => item.Line);
        }
        if (literalHeaders.Count != 0 || visual is null || visualHeaders.Count != 1) return false;

        Dictionary<string, int> bands = new(StringComparer.Ordinal);
        foreach (var line in visual)
        {
            ct.ThrowIfCancellationRequested();
            var normalized = NormalizeLine(string.Join(' ', line.Words.Select(word => word.Text)));
            if (!bands.TryAdd(normalized, line.Number)) bands[normalized] = 0;
        }
        // Transcript line numbers and visual bands are independent; only a unique, literal match can bridge them.
        var positions = metadata.Select(item => item.Line).Distinct()
            .ToDictionary(line => line, line => bands.GetValueOrDefault(NormalizeLine(sourceLines[line - 1])));
        return BindPreamble(metadata, certificate, new(page, fragmentOrdinal, visualHeaders[0], true),
            item => positions[item.Line]);
    }

    /// <summary>Keep only observed pre-table metadata, rejecting competing explicit document types in that span.</summary>
    private bool BindPreamble(List<OcrMetadataObservation> metadata, OcrMetadataObservation certificate,
        CandidateOcrHeader header, Func<OcrMetadataObservation, int> position)
    {
        int title = position(certificate);
        if (title <= 0 || title >= header.HeaderLine ||
            metadata.Any(item => CompetesWithPreamble(item, certificate, header, position(item)))) return false;
        Bind(metadata.Where(item => item.Line >= certificate.Line && position(item) >= title &&
            position(item) < header.HeaderLine), header);
        return true;
    }

    /// <summary>Refuse scope if an explicit competing type or a validity claim without unique visual placement might cover this table.</summary>
    private static bool CompetesWithPreamble(OcrMetadataObservation item, OcrMetadataObservation certificate,
        CandidateOcrHeader header, int position) => item != certificate &&
        (item.Assertion.Field == CandidateFields.DocumentType && item.Assertion.NormalizedValue is not null &&
            (header.Geometry || item.Line < header.HeaderLine) ||
        header.Geometry && position == 0 && item.Assertion.Field is CandidateFields.ValidFrom or CandidateFields.ValidTo);

    /// <summary>Associate each standalone assertion in the supplied preamble with its independently observed table.</summary>
    private void Bind(IEnumerable<OcrMetadataObservation> metadata, CandidateOcrHeader header)
    {
        foreach (var item in metadata) bindings.Add((item, header));
    }

    /// <summary>Rebase staged header metadata ordinals after combining the historical and certificate buffers.</summary>
    internal IReadOnlyDictionary<int, CandidateOcrHeader> Headers(int extensionBase, int certificateBase) =>
        bindings.ToDictionary(item => Ordinal(item.Metadata, extensionBase, certificateBase), item => item.Header);

    /// <summary>Rebase standalone original certificate type ordinals, including those without a verified table association.</summary>
    internal IReadOnlyDictionary<(int Page, int Fragment), int[]> Types(int extensionBase, int certificateBase) =>
        certificates.ToDictionary(item => item.Key, item => item.Value
            .Select(observation => Ordinal(observation, extensionBase, certificateBase)).ToArray());

    /// <summary>Compute the combined ordinal without changing the identity of any historical assertion.</summary>
    private static int Ordinal(OcrMetadataObservation item, int extensionBase, int certificateBase) =>
        (item.Existing ? extensionBase : certificateBase) + item.SourceOrdinal;

    /// <summary>Track issued and explicit draft observations for certificate scope, without treating a draft as a known type.</summary>
    private static bool IsCertificate(OcrMetadataObservation item) => CandidateMetadata.IsCertificateObservation(item.Assertion);

    /// <summary>Remove spacing differences from word-box storage; do not alter any character in the original citation.</summary>
    private static string NormalizeLine(string line) =>
        string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
