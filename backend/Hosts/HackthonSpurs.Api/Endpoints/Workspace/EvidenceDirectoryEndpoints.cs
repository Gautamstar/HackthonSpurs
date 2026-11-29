using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Workspace;

/// <summary>Expose the private read-only evidence directory to authenticated workplace roles.</summary>
internal static class EvidenceDirectoryEndpoints
{
    /// <summary>Register the directory GET on the authenticated API and no public passport or mutation route.</summary>
    internal static void Map(WebApplication app) =>
        app.MapGet(EvidenceDirectoryWire.Route, ListAsync).RequireAuthorization();

    /// <summary>Validate the query and cursor, then return the bounded page from the workspace read port.</summary>
    private static async Task<IResult> ListAsync(string collection, HttpRequest request, IEvidenceDirectoryReads reads,
        CancellationToken ct)
    {
        if (EvidenceDirectoryRequest.Parse(collection, request.Query) is not { } filter)
            return ApiProblems.Error(Errors.InvalidEvidenceDirectoryRequest);
        var token = EvidenceDirectoryRequest.Read(request.Query, EvidenceDirectoryWire.Cursor);
        var after = token is null ? null : EvidenceDirectoryCursorCodec.Decode(filter, token);
        if (token is not null && after is null) return ApiProblems.Error(Errors.InvalidEvidenceDirectoryRequest);
        var page = await reads.ListAsync(filter, after, ct);
        return !page.AnchorFound ? ApiProblems.Error(Errors.InvalidEvidenceDirectoryRequest)
            : Results.Ok(new { page.Items, NextCursor = EvidenceDirectoryCursorCodec.Encode(filter, page.NextAnchor) });
    }
}
