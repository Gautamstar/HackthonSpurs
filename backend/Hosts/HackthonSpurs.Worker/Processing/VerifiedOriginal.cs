using System.Security.Cryptography;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Processing;

/// <summary>Load originals from private storage and verify the exact bytes a claim authorized.</summary>
/// <param name="root">Absolute path to the read-only originals directory.</param>
internal sealed class VerifiedOriginal(string root)
{
    /// <summary>Read and verify a claimed original or return a classified failure without any bytes.</summary>
    /// <param name="claim">Claim carrying the expected document ID and length.</param>
    /// <param name="maxBytes">Hard byte limit for this reading lane.</param>
    /// <param name="hash">Expected digest for the file in this lane.</param>
    /// <param name="ct">Job cancellation signal.</param>
    internal async Task<(byte[]? Bytes, ReadOutcome? Failure)> LoadAsync(ReadingClaim claim, int maxBytes, string hash, CancellationToken ct)
    {
        try
        {
            if (claim.ByteCount <= 0 || claim.ByteCount > maxBytes)
                return (null, new(Error: Errors.OriginalMismatch.Code));
            using var input = File.OpenRead(Path.Combine(root, claim.Id.ToString("N") + Wire.OriginalSuffix));
            if (input.Length != claim.ByteCount) return (null, new(Error: Errors.OriginalMismatch.Code));
            var bytes = new byte[(int)claim.ByteCount];
            await input.ReadExactlyAsync(bytes, ct);
            return Convert.ToHexStringLower(SHA256.HashData(bytes)) == hash
                ? (bytes, null) : (null, new(Error: Errors.OriginalMismatch.Code));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { return (null, new(Error: Errors.OriginalUnavailable.Code, Retryable: true)); }
    }
}
