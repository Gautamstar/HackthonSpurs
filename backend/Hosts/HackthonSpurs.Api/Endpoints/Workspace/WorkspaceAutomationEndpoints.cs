using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Workspace;

/// <summary>Expose a private read-only workspace activity summary to authenticated workspace roles.</summary>
internal static class WorkspaceAutomationEndpoints
{
    /// <summary>Register the single private GET endpoint; app's standard HTTP pipeline sets no-store on all responses.</summary>
    internal static void Map(WebApplication app) =>
        app.MapGet(WorkspaceAutomationWire.Route, ReadAsync).RequireAuthorization();

    /// <summary>Return the whole-workspace summary with no inputs identifying individual documents.</summary>
    private static async Task<IResult> ReadAsync(WorkspaceAutomationQueries queries, CancellationToken ct) =>
        Results.Ok(await queries.ReadAsync(ct));
}
