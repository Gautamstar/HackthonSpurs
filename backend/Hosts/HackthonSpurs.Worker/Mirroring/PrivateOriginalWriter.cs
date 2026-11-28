using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using HackthonSpurs.Application.Processing;
using Amazon.Runtime;
using Microsoft.Extensions.Logging;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Mirroring;

/// <summary>Configured private destination and read-only local source.</summary>
internal sealed record MirrorLocation(string Root, string Bucket);

/// <summary>Send the committed bytes to a deterministic private key; no public ACL, list, delete or shared link.</summary>
/// <param name="s3">SDK client configured only for this destination.</param>
/// <param name="location">Local root and dedicated destination bucket.</param>
/// <param name="logger">Safe per-receipt diagnostics without provider response details.</param>
internal sealed class PrivateOriginalWriter(IAmazonS3 s3, MirrorLocation location, ILogger<PrivateOriginalWriter> logger) : IOriginalMirrorWriter
{
    /// <inheritdoc />
    public async Task<bool> TryCopyAsync(OriginalMirrorClaim claim, CancellationToken ct)
    {
        try { await CopyAsync(claim, ct); return true; }
        catch (Exception ex) when (ex is AmazonClientException or AmazonServiceException or IOException
            or InvalidDataException or UnauthorizedAccessException or HttpRequestException or TimeoutException)
        {
            logger.LogWarning(ResourceText.MirrorDeferred, claim.Id);
            return false;
        }
    }

    /// <summary>Verify the claim against the original and await its acknowledged upload, bounded by ct.</summary>
    private async Task CopyAsync(OriginalMirrorClaim claim, CancellationToken ct)
    {
        var name = claim.Id.ToString("N") + Wire.OriginalSuffix;
        await using var input = File.OpenRead(Path.Combine(location.Root, name));
        if (input.Length != claim.Size) throw new InvalidDataException();
        var digest = await SHA256.HashDataAsync(input, ct);
        if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(claim.Sha256)))
            throw new InvalidDataException();
        input.Position = 0;
        var request = new PutObjectRequest
        {
            BucketName = location.Bucket, Key = Wire.MirrorPrefix + name, ContentType = claim.MediaType,
            InputStream = input, ChecksumSHA256 = Convert.ToBase64String(digest), AutoCloseStream = false
        };
        await s3.PutObjectAsync(request, ct);
    }
}
