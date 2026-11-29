using System.Globalization;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Documents;

internal static class DocumentInventoryEndpoint
{
    /// <summary>Return a bounded workspace receipt inventory without loading original files or readings.</summary>
    /// <param name="request">Authenticated request with an optional offset or cursor and a limit.</param>
    /// <param name="reads">Summary-only receipt projection.</param>
    /// <param name="ct">Request cancellation.</param>
    internal static async Task<IResult> Handle(HttpRequest request, IDocumentInventoryReads reads, CancellationToken ct)
    {
        if (!ReadNumber(request, Wire.InventoryOffset, 0, out int offset) ||
            offset > int.MaxValue - Policy.MaxDocumentInventoryPage ||
            !ReadNumber(request, Wire.InventoryLimit, Policy.DefaultDocumentInventoryPage, out int limit) ||
            limit is < 1 or > Policy.MaxDocumentInventoryPage)
            return ApiProblems.Error(Errors.InvalidDocumentInventoryRequest);

        DocumentInventoryCursor? before = null;
        if (request.Query.TryGetValue(Wire.InventoryCursor, out var cursor) &&
            (cursor.Count != 1 || request.Query.ContainsKey(Wire.InventoryOffset) ||
                (before = DocumentInventoryCursorCodec.Decode(cursor[0])) is null))
            return ApiProblems.Error(Errors.InvalidDocumentInventoryRequest);

        var page = await reads.ListAsync(offset, before, limit, ct);
        return Results.Ok(new { page.Items, page.NextOffset, NextCursor = DocumentInventoryCursorCodec.Encode(page.Next) });
    }

    /// <summary>Read one unsigned decimal query parameter named name from request, or default to fallback.</summary>
    private static bool ReadNumber(HttpRequest request, string name, int fallback, out int value)
    {
        value = fallback;
        return !request.Query.TryGetValue(name, out var values) ||
            values.Count == 1 && int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
