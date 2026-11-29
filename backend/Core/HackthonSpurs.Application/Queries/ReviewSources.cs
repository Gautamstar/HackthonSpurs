using System.Security.Cryptography;
using System.Text.Json;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Resolve review identities over the existing bounded candidate projection without updating it.</summary>
/// <param name="extract">Read-only receipt candidate use case.</param>
public sealed class ReviewSources(ExtractEvidenceCandidates extract)
{
    /// <summary>Load the reviewable projection for documentId, with optional internal binding to the technical publication.</summary>
    public async Task<ReviewResult<CandidateProjection>> LoadAsync(Guid documentId, CancellationToken ct, bool includeFingerprint = false)
    {
        var view = await extract.ExecuteAsync(documentId, ct, includeFingerprint);
        return view switch
        {
            null => new(Error: Errors.DocumentNotFound),
            { Availability: ReadingAvailability.Failed } => new(Error: Errors.ProcessingFailed),
            { Availability: ReadingAvailability.Pending } => new(Error: Errors.ResultNotReady),
            { LimitExceeded: true } => new(Error: Errors.CandidatesOverBudget),
            { Projection: { } projection } => new(projection),
            _ => new(Error: Errors.ServiceUnavailable)
        };
    }

    /// <summary>Find only the exact target in its own current projection; ct cancels potentially large scans.</summary>
    public async Task<ReviewResult<ReviewSource>> FindAsync(ReviewTarget target, CancellationToken ct)
    {
        var result = await LoadAsync(target.DocumentId, ct);
        if (result.Value is not { } projection) return new(Error: result.Error);
        for (int index = 0; index < projection.Assertions.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var source = At(projection, index);
            if (source.Target == target) return new(source);
        }
        return new(Error: Errors.ReviewAssertionNotFound);
    }

    /// <summary>Mint the lowercase identity for an ordinal in the published projection, including its exact cited payload.</summary>
    internal static ReviewSource At(CandidateProjection projection, int ordinal)
    {
        var assertion = projection.Assertions[ordinal];
        var identity = JsonSerializer.SerializeToUtf8Bytes(new
        {
            projection.DocumentId, projection.Version, ordinal, assertion
        });
        string id = Convert.ToHexStringLower(SHA256.HashData(identity));
        return new(new(projection.DocumentId, id), projection.Version, assertion);
    }
}
