using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.AspNetCore.WebUtilities;

namespace HackthonSpurs.Api.Endpoints.Documents;

/// <summary>Expose private provisional rows independently of the authorized review workflow.</summary>
internal static class DocumentObservationEndpoint
{
    /// <summary>Inspect a receipt by id, using a document-bound cursor or an exact cited row from request.</summary>
    /// <param name="id">Receipt UUID of the private source.</param>
    /// <param name="request">Incoming optional pagination or exact row selection.</param>
    /// <param name="configuration">Original-download policy of the current deployment.</param>
    /// <param name="reads">Read-only source projection.</param>
    /// <param name="ct">Request cancellation.</param>
    internal static async Task<IResult> Handle(string id, HttpRequest request, IConfiguration configuration,
        IDocumentObservationReads reads,
        CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var key)) return ApiProblems.InvalidId();
        var query = request.Query;
        int limit = ObservationDetail.DefaultLimit, after = 0;
        if (query.Any(k => k.Value.Count != 1 || k.Key is not
            (Wire.InventoryLimit or Wire.InventoryCursor or ObservationDetail.RowKey or ObservationDetail.Version
             or ObservationDetail.SourceFingerprint))) return ApiProblems.Error(Errors.InvalidObservationQuery);
        if (query.TryGetValue(Wire.InventoryLimit, out var size) &&
            (!int.TryParse(size[0], NumberStyles.None, CultureInfo.InvariantCulture, out limit)
            || limit is < 1 or > ObservationDetail.MaxLimit)) return ApiProblems.Error(Errors.InvalidObservationQuery);
        string? rowKey = query[ObservationDetail.RowKey].FirstOrDefault();
        if (rowKey != null && (string.IsNullOrWhiteSpace(rowKey) || Encoding.UTF8.GetByteCount(rowKey) > ObservationDetail.MaxRowKeyBytes ||
            rowKey.Any(char.IsControl))) return ApiProblems.Error(Errors.InvalidObservationQuery);
        if (query.TryGetValue(Wire.InventoryCursor, out var cursor) &&
            (rowKey is not null || !Decode(cursor[0], key, out after))) return ApiProblems.Error(Errors.InvalidObservationQuery);
        int pinned = ObservationQueue.Version;
        bool hasVersion = query.TryGetValue(ObservationDetail.Version, out var version);
        if (hasVersion &&
            (!int.TryParse(version[0], NumberStyles.None, CultureInfo.InvariantCulture, out pinned) || pinned < 1))
            return ApiProblems.Error(Errors.InvalidObservationQuery);
        bool hasFingerprint = query.TryGetValue(ObservationDetail.SourceFingerprint, out var fingerprintValues);
        string? fingerprint = fingerprintValues.FirstOrDefault();
        if (hasFingerprint && (fingerprint is null || rowKey is null || !hasVersion || !ValidFingerprint(fingerprint)))
            return ApiProblems.Error(Errors.InvalidObservationQuery);
        var page = await reads.ReadAsync(key, after, limit, rowKey, ct, fingerprint);
        if (page is null) return ApiProblems.NotFound();
        if (page.ProjectionVersion != pinned || !page.FingerprintMatches)
            return ApiProblems.Error(Errors.ObservationVersionChanged);
        if (rowKey is not null && page.Items.Length == 0) return ApiProblems.Error(Errors.ObservationRowNotFound);
        return Results.Ok(new { page.DocumentId, page.ReadingState, page.Status, page.FailureCode, page.MediaType,
            page.SendToOcr, OriginalDownloadAllowed = !configuration.GetValue<bool>(SettingNames.ObjectStoreEnabled),
            page.CreatedAt, page.ProjectionVersion, page.SourceFingerprint, page.ReaderVersion,
            page.Issues, page.ObservedRows, page.RowCount, page.FieldCount,
            Items = page.Items.Select(row => ObservedRowDetails.Project(row, page.ReaderVersion)).ToArray(),
            NextCursor = page.NextOrdinal is { } ordinal ? Encode(key, ordinal) : null });
    }

    /// <summary>Validate an exact lowercase SHA-256 publication fingerprint before reading any rows.</summary>
    private static bool ValidFingerprint(string value) => value.Length == Policy.ReviewDigestLength &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Encode receipt id, current version and the last published ordinal as one URL-safe cursor.</summary>
    private static string Encode(Guid id, int ordinal)
    {
        Span<byte> bytes = stackalloc byte[24];
        id.TryWriteBytes(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], ObservationQueue.Version);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[20..], ordinal);
        return WebEncoders.Base64UrlEncode(bytes.ToArray());
    }

    /// <summary>Reject malformed tokens or anchors for another receipt id/version; return the exclusive ordinal.</summary>
    private static bool Decode(string? token, Guid id, out int ordinal)
    {
        ordinal = 0;
        if (token?.Length != 32 || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return false;
        var bytes = WebEncoders.Base64UrlDecode(token);
        return new Guid(bytes.AsSpan(0, 16)) == id &&
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16)) == ObservationQueue.Version &&
            (ordinal = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(20))) > 0;
    }
}
