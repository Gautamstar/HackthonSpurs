using System.Text.Json;
using System.Text.Json.Serialization;
using HackthonSpurs.Api.Auth.Sessions;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Workspace;

/// <summary>Expose only the authenticated account's deliberate work continuation.</summary>
internal static class WorkContinuationEndpoints
{
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        NumberHandling = JsonNumberHandling.Strict
    };

    /// <summary>Register the private no-store GET and the administrator-only marked POST on app.</summary>
    internal static void Map(WebApplication app)
    {
        app.MapGet(WorkContinuationWire.Route, GetAsync).RequireAuthorization();
        app.MapPost(WorkContinuationWire.Route, SaveAsync).RequireAuthorization(Wire.AdminRole);
    }

    /// <summary>Load only context's authorized work pointer, not an account supplied by a client.</summary>
    private static async Task<IResult> GetAsync(HttpContext context, ReadWorkContinuation read, CancellationToken ct) =>
        context.Features.Get<UserView>() is { } viewer ? Results.Ok(await read.ExecuteAsync(viewer, ct)) :
            ApiProblems.Error(Errors.AuthenticationRequired);

    /// <summary>Read a strict bounded change from context and pass only the server-verified account/session to save.</summary>
    private static async Task<IResult> SaveAsync(HttpContext context, SaveWorkContinuation save, CancellationToken ct)
    {
        if (context.Features.Get<UserView>() is not { } viewer) return ApiProblems.Error(Errors.AuthenticationRequired);
        var request = context.Request;
        if (!request.HasJsonContentType()) return ApiProblems.Error(Errors.InvalidWorkContinuationRequest);
        if (request.ContentLength > WorkContinuationWire.MaxBody) return ApiProblems.Error(Errors.WorkContinuationBodyTooLarge);

        WorkContinuationChange? change;
        var buffer = new byte[WorkContinuationWire.MaxBody + 1];
        try
        {
            int count = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
            if (count > WorkContinuationWire.MaxBody) return ApiProblems.Error(Errors.WorkContinuationBodyTooLarge);
            change = JsonSerializer.Deserialize<WorkContinuationChange>(buffer.AsSpan(0, count), Strict);
        }
        catch (JsonException) { return ApiProblems.Error(Errors.InvalidWorkContinuationRequest); }
        if (change is null) return ApiProblems.Error(Errors.InvalidWorkContinuationRequest);

        var result = await save.ExecuteAsync(viewer.Id, SessionTokens.Read(request), change, ct);
        return result.Error is { } error ? ApiProblems.Error(error) : Results.Ok(result.Value);
    }
}
