using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class CandidateChecks
{
    /// <summary>Verify publication state, stored identity, read-only delegation, bounds and both extraction lanes.</summary>
    internal static async Task RunAsync()
    {
        var id = Guid.NewGuid();
        var reads = new StoredResult(id);
        var service = new ExtractEvidenceCandidates(reads);
        Check.Require(await service.ExecuteAsync(Guid.NewGuid(), default) is null, "Unknown receipt must stay unknown.");
        reads.Result = new(ReadingAvailability.Pending, "{");
        Check.Require((await service.ExecuteAsync(id, default)) is { Availability: ReadingAvailability.Pending, Projection: null },
            "A pending result must not be parsed.");
        reads.Result = new(ReadingAvailability.Failed, "{");
        Check.Require((await service.ExecuteAsync(id, default)) is { Availability: ReadingAvailability.Failed, Projection: null },
            "A failed reading must not turn into a successful empty projection.");
        reads.Result = new(ReadingAvailability.Published, "{");
        Check.Require((await service.ExecuteAsync(id, default)) is { Availability: ReadingAvailability.Published, Projection: null },
            "An invalid publication must not produce evidence.");
        reads.Result = new(ReadingAvailability.Published, OcrResult(Guid.NewGuid(), "PART P-17"));
        Check.Require((await service.ExecuteAsync(id, default))?.Projection is null,
            "A stored publication from another receipt must not be interpreted.");
        reads.Result = new(ReadingAvailability.Published, OcrResult(id, new string(' ', 20000) + "PART P-17"));
        Check.Require((await service.ExecuteAsync(id, default))?.Projection?.Assertions.Count == 1 && reads.Calls == 6,
            "Projection must call only the existing result query, once per request.");
        reads.Result = new(ReadingAvailability.Published, OcrResult(id, Enumerable.Repeat(
            string.Concat(Enumerable.Repeat("HS: 7318.15\n", 1000)), 6).ToArray()));
        Check.Require((await service.ExecuteAsync(id, default)) is { Projection: null, LimitExceeded: true },
            "Exceeding the output limit must not return a truncated success.");
        await CandidateOcrChecks.RunAsync();
        await CandidateExtensionChecks.RunAsync();
        await CandidateGeometryChecks.RunAsync();
        await CandidateCertificateChecks.RunAsync();
        await SpurTableChecks.RunAsync();
        await CandidateWorkbookChecks.RunAsync();
    }

    /// <summary>Create a stored OCR publication from invented page texts, with a located boundary warning.</summary>
    internal static string OcrResult(Guid id, params string[] pages) => JsonSerializer.Serialize(new
    {
        documentId = id,
        version = Wire.Version,
        readerVersion = "spur/1:synthetic",
        fragments = pages.Select((text, index) => new
        {
            method = "ocr",
            text,
            locator = new { kind = "page", page = index + 1 }
        }),
        warnings = new[] { new { code = "ocr_record_boundaries_unverified", message = "Synthetic test warning.",
            locator = new { kind = "page", page = 1 } } }
    });

    /// <summary>Exercise the public use case from invented stored-result JSON and require a complete receipt projection.</summary>
    internal static async Task<CandidateProjection> ProjectAsync(Guid id, string json)
    {
        var reads = new StoredResult(id) { Result = new(ReadingAvailability.Published, json) };
        var view = await new ExtractEvidenceCandidates(reads).ExecuteAsync(id, default);
        Check.Require(view?.Projection is { Version: 1 } projection && projection.DocumentId == id && reads.Calls == 1,
            "Expected one successful projection from the original receipt query.");
        return view!.Projection!;
    }

    /// <summary>Expose only one stored result under its original opaque ID; other read paths are unexpected.</summary>
    private sealed class StoredResult(Guid id) : IDocumentReads
    {
        internal DocumentResultView? Result { get; set; }
        internal int Calls { get; private set; }

        /// <inheritdoc />
        public Task<DocumentResultView?> GetResultAsync(Guid key, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls++;
            return Task.FromResult(key == id ? Result : null);
        }

        /// <inheritdoc />
        public Task<DocumentStatusView?> GetStatusAsync(Guid key, CancellationToken ct) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<DocumentIndexStatusView?> GetIndexStatusAsync(Guid key, CancellationToken ct) => throw new NotSupportedException();
    }
}
