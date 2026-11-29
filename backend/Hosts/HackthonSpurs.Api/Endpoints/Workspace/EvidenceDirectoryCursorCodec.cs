using System.Security.Cryptography;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.AspNetCore.WebUtilities;

namespace HackthonSpurs.Api.Endpoints.Workspace;

/// <summary>Carry only an opaque row anchor, bound to the validated query; never use a cursor as authorization.</summary>
internal static class EvidenceDirectoryCursorCodec
{
    private const int DigestBytes = 32;

    /// <summary>Encode a continuation for filter after the final row, or omit it when no continuation exists.</summary>
    internal static string? Encode(EvidenceDirectoryFilter filter, string? anchor)
    {
        if (anchor is null) return null;
        var bytes = new byte[1 + DigestBytes * 2];
        bytes[0] = EvidenceDirectoryWire.CursorVersion;
        Context(filter).CopyTo(bytes, 1);
        Convert.FromHexString(anchor).CopyTo(bytes, 1 + DigestBytes);
        return WebEncoders.Base64UrlEncode(bytes);
    }

    /// <summary>Verify that a fixed-size token belongs to this exact collection, scope, search, ordering and status filter.</summary>
    internal static string? Decode(EvidenceDirectoryFilter filter, string token)
    {
        if (token.Length != EvidenceDirectoryWire.CursorLength || !token.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_')) return null;
        var bytes = WebEncoders.Base64UrlDecode(token);
        if (bytes.Length != 1 + DigestBytes * 2 || bytes[0] != EvidenceDirectoryWire.CursorVersion ||
            WebEncoders.Base64UrlEncode(bytes) != token ||
            !CryptographicOperations.FixedTimeEquals(bytes.AsSpan(1, DigestBytes), Context(filter))) return null;
        return Convert.ToHexStringLower(bytes.AsSpan(1 + DigestBytes, DigestBytes));
    }

    /// <summary>Bind to the current generation and all selection dimensions; page length can change without changing row order.</summary>
    private static byte[] Context(EvidenceDirectoryFilter filter) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new { Version = ObservationQueue.Version, filter.Collection, filter.Sort, filter.Search, filter.Status,
            filter.Kind, filter.DocumentId, filter.ScopeKey }));
}
