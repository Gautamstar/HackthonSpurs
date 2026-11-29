using System.Security.Cryptography;
using System.Text.Json;

namespace HackthonSpurs.Application.Queries;

/// <summary>Fingerprint exact server-side operands or replay inputs without exposing protected evidence.</summary>
internal static class ProductProofDigest
{
    /// <summary>Return a stable lowercase digest for the supplied controlled value representation.</summary>
    internal static string Of<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
