using System.Buffers.Binary;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.AspNetCore.WebUtilities;

namespace HackthonSpurs.Api.Endpoints.Documents;

internal static class DocumentInventoryCursorCodec
{
    /// <summary>Encode the last receipt anchor as a fixed-length, URL-safe token.</summary>
    /// <param name="cursor">Last receipt key or null if no further page is available.</param>
    internal static string? Encode(DocumentInventoryCursor? cursor)
    {
        if (cursor is null) return null;
        var bytes = new byte[sizeof(long) + 16];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, cursor.CreatedAt.UtcTicks);
        cursor.Id.TryWriteBytes(bytes.AsSpan(sizeof(long)));
        return WebEncoders.Base64UrlEncode(bytes);
    }

    /// <summary>Validate and decode a bounded inventory token without exposing parse failures.</summary>
    /// <param name="token">Opaque token returned by a previous inventory response.</param>
    internal static DocumentInventoryCursor? Decode(string? token)
    {
        if (token?.Length != Policy.DocumentInventoryCursorLength || !token.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_')) return null;
        var bytes = WebEncoders.Base64UrlDecode(token);
        long ticks = BinaryPrimitives.ReadInt64LittleEndian(bytes);
        var id = new Guid(bytes.AsSpan(sizeof(long)));
        return id != Guid.Empty && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            ? new(new DateTimeOffset(ticks, TimeSpan.Zero), id) : null;
    }
}
