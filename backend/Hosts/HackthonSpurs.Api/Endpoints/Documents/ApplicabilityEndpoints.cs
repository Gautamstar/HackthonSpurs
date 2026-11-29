using System.Globalization;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Documents;

/// <summary>Expose both private directions of source applicability without accepting mutations.</summary>
internal static class ApplicabilityEndpoints
{
    /// <summary>Map the authenticated applicability read onto the existing documents route group.</summary>
    internal static void Map(RouteGroupBuilder documents) =>
        documents.MapGet(ApplicabilityWire.Route, ReadAsync).RequireAuthorization();

    /// <summary>Resolve the exact id and one rowKey from request using the current private applicability query.</summary>
    private static async Task<IResult> ReadAsync(string id, HttpRequest request, ApplicabilityQueries queries,
        CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var documentId) || documentId == Guid.Empty) return ApiProblems.InvalidId();
        var query = request.Query;
        int version = ObservationQueue.Version;
        if (query.Any(item => item.Value.Count != 1 || item.Key is not (ObservationDetail.RowKey or ObservationDetail.Version)) ||
            !query.TryGetValue(ObservationDetail.RowKey, out var keys) ||
            query.TryGetValue(ObservationDetail.Version, out var pinned) &&
                (!int.TryParse(pinned[0], NumberStyles.None, CultureInfo.InvariantCulture, out version) || version < 1))
            return ApiProblems.Error(Errors.InvalidObservationQuery);
        var result = await queries.ExecuteAsync(documentId, keys[0]!, version, ct);
        return result.Error is { } error ? ApiProblems.Error(error) : Results.Ok(result.Value);
    }
}
