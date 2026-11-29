using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read one stored result and project candidate evidence without writing, reopening or resubmitting it.</summary>
/// <param name="reads">Existing read-only receipt and publication query.</param>
public sealed class ExtractEvidenceCandidates(IDocumentReads reads)
{
    /// <summary>Project only a published, matching result; preserve unknown, pending and failed states.</summary>
    /// <param name="id">Opaque document receipt to inspect.</param>
    /// <param name="ct">Cancellation for reading and projecting the stored result.</param>
    /// <param name="includeFingerprint">Bind the exact technical publication when the private proof caller needs it.</param>
    public async Task<CandidateProjectionView?> ExecuteAsync(Guid id, CancellationToken ct, bool includeFingerprint = false)
    {
        var result = await reads.GetResultAsync(id, ct);
        if (result is null) return null;
        try
        {
            if (result.Availability != ReadingAvailability.Published || result.ResultJson is not { } json ||
                Project(id, json, ct) is not { } projection) return new(result.Availability);
            return new(result.Availability, includeFingerprint ? projection with
            {
                SourceFingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)))
            } : projection);
        }
        catch (CandidateProjectionLimitException)
        {
            return new(result.Availability, LimitExceeded: true);
        }
    }

    /// <summary>Dispatch verified receipt text to either native workbook or original-page rules.</summary>
    /// <param name="id">Receipt expected in the publication.</param>
    /// <param name="json">Stored result JSON, not original file bytes.</param>
    /// <param name="ct">Cancellation checked during candidate extraction.</param>
    private static CandidateProjection? Project(Guid id, string json, CancellationToken ct)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = Policy.ReadingDepth });
            var root = document.RootElement;
            if (root.GetProperty(WireFields.DocumentId).GetGuid() != id ||
                root.GetProperty(WireFields.Version).GetString() != Wire.Version)
                return null;
            var fragments = root.GetProperty(WireFields.Fragments);
            var reader = root.GetProperty(WireFields.ReaderVersion).GetString();
            if (reader == Wire.WorkbookVersion) return WorkbookCandidateRules.Project(id, root, fragments, ct);
            var structured = reader?.StartsWith(Wire.SpurTablePrefix, StringComparison.Ordinal) == true;
            var prior = OcrCandidateRules.Project(id, fragments, ct, structured);
            var evidence = reader == Wire.LocalPdfVersion || structured
                ? BlanketGoodsCertificate.Extend(prior, fragments, ct, structured) : prior;
            return structured ? PrintedBomReviewCandidates.Extend(evidence, fragments, ct) : evidence;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentException)
        {
            // A damaged publication yields no evidence and no source text in HTTP diagnostics.
            return null;
        }
    }
}
