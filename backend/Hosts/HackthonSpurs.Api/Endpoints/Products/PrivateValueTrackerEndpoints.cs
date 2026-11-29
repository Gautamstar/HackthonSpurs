using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Products;

/// <summary>Expose the read-only workbook value tracker through the existing private product authorization group.</summary>
internal static class PrivateValueTrackerEndpoints
{
    /// <summary>Map explicit receipt scope discovery and tracker reads on the authenticated products group.</summary>
    internal static void Map(RouteGroupBuilder products)
    {
        products.MapGet(TrackerWire.Scopes, ScopesAsync);
        products.MapGet(TrackerWire.Route, TrackerAsync);
    }

    /// <summary>Discover recognized native product and revision choices from the selected receipt in request.</summary>
    private static async Task<IResult> ScopesAsync(HttpRequest request, PrivateValueTrackerQueries queries, CancellationToken ct)
    {
        if (!Receipt(request.Query, TrackerWire.BomReceiptId, out var bom))
            return ApiProblems.Error(Errors.InvalidProductRequest);
        return Respond(await queries.ScopesAsync(bom, ct));
    }

    /// <summary>Read the explicit product, revision, BOM and optional separate costing receipt in request.</summary>
    private static async Task<IResult> TrackerAsync(HttpRequest request, PrivateValueTrackerQueries queries, CancellationToken ct)
    {
        var query = request.Query;
        if (!Key(query, TrackerWire.ProductKey, out var productKey) || !Key(query, TrackerWire.Revision, out var revision) ||
            !Receipt(query, TrackerWire.BomReceiptId, out var bom))
            return ApiProblems.Error(Errors.InvalidProductRequest);
        Guid? costing = null;
        if (query.ContainsKey(TrackerWire.CostingReceiptId))
        {
            if (!Receipt(query, TrackerWire.CostingReceiptId, out var receipt))
                return ApiProblems.Error(Errors.InvalidProductRequest);
            costing = receipt;
        }
        return Respond(await queries.ReadAsync(new(productKey, revision, bom, costing), ct));
    }

    /// <summary>Parse exactly one non-empty canonical UUID parameter with the requested query name.</summary>
    private static bool Receipt(IQueryCollection query, string name, out Guid value)
    {
        value = Guid.Empty;
        return query.TryGetValue(name, out var raw) && raw.Count == 1 &&
            Guid.TryParseExact(raw[0], "D", out value) && value != Guid.Empty;
    }

    /// <summary>Accept only one bounded, nonblank exact key for the named query parameter; do not trim or normalize it.</summary>
    private static bool Key(IQueryCollection query, string name, out string value)
    {
        value = string.Empty;
        if (!query.TryGetValue(name, out var raw) || raw.Count != 1 ||
            raw[0] is not { Length: > 0 and <= Policy.MaxCandidateValue } text ||
            text != text.Trim() || text.Any(char.IsControl))
            return false;
        value = text;
        return true;
    }

    /// <summary>Map the safe application result to JSON or an existing public catalog problem.</summary>
    private static IResult Respond<T>(ReviewResult<T> outcome) where T : class =>
        outcome.Error is { } error ? ApiProblems.Error(error) : Results.Ok(outcome.Value);
}
