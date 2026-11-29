namespace HackthonSpurs.Application.Queries;

/// <summary>Locate transcript-only metadata assertions and structurally observed table headings without mixing visual ordinals.</summary>
internal sealed record OcrTranscriptSupport(int LegacyHeaderLine, IReadOnlyList<int> Headers,
    IReadOnlyDictionary<int, int> MetadataLines, bool HasRows);
