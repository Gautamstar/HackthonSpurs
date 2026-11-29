using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Api.Auth;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Products;

/// <summary>Expose private product proof reads and explicitly authorized append-only decisions.</summary>
internal static class ProductLineEndpoints
{
    private static readonly JsonSerializerOptions StrictBody = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        NumberHandling = JsonNumberHandling.Strict
    };

    /// <summary>Map private product read and administrator mutation routes in app.</summary>
    internal static void Map(WebApplication app)
    {
        var lines = app.MapGroup(ProductWire.Lines).RequireAuthorization();
        PrivateValueTrackerEndpoints.Map(lines);
        lines.MapGet("", ListAsync);
        lines.MapPost("", CreateAsync).RequireAuthorization(Wire.JudgeWritePolicy).WithMetadata(new JudgeWrite());
        lines.MapGet(Wire.ById, DetailAsync);
        lines.MapPost(ProductWire.Links, LinkAsync).RequireAuthorization(Wire.JudgeWritePolicy).WithMetadata(new JudgeWrite());
        lines.MapPost(ProductWire.Reliance, RelyAsync).RequireAuthorization(Wire.JudgeWritePolicy).WithMetadata(new JudgeWrite());
        lines.MapGet(ProductWire.History, HistoryAsync);
    }

    /// <summary>List a bounded page of private baselines using the request query limits.</summary>
    private static async Task<IResult> ListAsync(HttpRequest request, ProductLineQueries queries, CancellationToken ct)
    {
        if (!Number(request, Wire.ReviewOffset, 0, out int offset) ||
            !Number(request, Wire.ReviewLimit, Policy.DefaultProductPage, out int limit))
            return ApiProblems.Error(Errors.InvalidProductRequest);
        return Respond(await queries.ListAsync(offset, limit, ct));
    }

    /// <summary>Show current source comparisons and recent decisions using the private line id.</summary>
    private static async Task<IResult> DetailAsync(string id, ProductLineQueries queries, CancellationToken ct) =>
        Guid.TryParseExact(id, "D", out var lineId) && lineId != Guid.Empty
            ? Respond(await queries.DetailAsync(lineId, ct)) : ApiProblems.Error(Errors.InvalidProductRequest);

    /// <summary>Read paged audit history for id and the explicitly requested comparison field.</summary>
    private static async Task<IResult> HistoryAsync(string id, HttpRequest request, ProductLineQueries queries, CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var lineId) || lineId == Guid.Empty ||
            !request.Query.TryGetValue(ProductWire.Field, out var fields) || fields.Count != 1 ||
            !Number(request, Wire.ReviewAfterVersion, 0, out int after) ||
            !Number(request, Wire.ReviewLimit, Policy.DefaultProductPage, out int limit))
            return ApiProblems.Error(Errors.InvalidProductRequest);
        return Respond(await queries.HistoryAsync(lineId, fields[0]!, after, limit, ct));
    }

    /// <summary>Create a baseline as the administrator resolved from the current context.</summary>
    private static Task<IResult> CreateAsync(HttpContext context, CreateProductLine command, CancellationToken ct) =>
        RunBodyAsync<ProductCreateInput, ProductLine>(context, command.ExecuteAsync, ct);

    /// <summary>Link an exact approved physical row to id as the administrator resolved from context.</summary>
    private static Task<IResult> LinkAsync(string id, HttpContext context, LinkProductSource command, CancellationToken ct) =>
        Guid.TryParseExact(id, "D", out var lineId) && lineId != Guid.Empty
            ? RunBodyAsync<ProductLinkInput, ProductLineDetail>(context,
                (input, actor, token) => command.ExecuteAsync(lineId, input, actor, token), ct)
            : Task.FromResult<IResult>(ApiProblems.Error(Errors.InvalidProductRequest));

    /// <summary>Save one justified decision for id using the administrator and bounded JSON from context.</summary>
    private static Task<IResult> RelyAsync(string id, HttpContext context, SaveProductReliance command, CancellationToken ct) =>
        Guid.TryParseExact(id, "D", out var lineId) && lineId != Guid.Empty
            ? RunBodyAsync<ProductRelianceInput, ProductRelianceDecision>(context,
                (input, actor, token) => command.ExecuteAsync(lineId, input, actor, token), ct)
            : Task.FromResult<IResult>(ApiProblems.Error(Errors.InvalidProductRequest));

    /// <summary>Parse strict bounded request JSON and invoke run with the server-authenticated actor on success.</summary>
    internal static async Task<IResult> RunBodyAsync<TInput, TOutput>(HttpContext context,
        Func<TInput, Guid, CancellationToken, Task<ReviewResult<TOutput>>> run, CancellationToken ct)
        where TInput : class where TOutput : class
    {
        if (context.Features.Get<UserView>() is not { } actor) return ApiProblems.Error(Errors.AuthenticationRequired);
        if (!context.Request.HasJsonContentType()) return ApiProblems.Error(Errors.InvalidProductRequest);
        if (context.Request.ContentLength > Policy.MaxProductBody) return ApiProblems.Error(Errors.ProductBodyTooLarge);

        TInput? input;
        var buffer = new byte[Policy.MaxProductBody + 1];
        try
        {
            int size = await context.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
            if (size > Policy.MaxProductBody) return ApiProblems.Error(Errors.ProductBodyTooLarge);
            input = JsonSerializer.Deserialize<TInput>(buffer.AsSpan(0, size), StrictBody);
        }
        catch (JsonException)
        {
            return ApiProblems.Error(Errors.InvalidProductRequest);
        }
        return input is null ? ApiProblems.Error(Errors.InvalidProductRequest) : Respond(await run(input, actor.Id, ct));
    }

    /// <summary>Read exactly one decimal query value named name or use fallback when it is absent.</summary>
    private static bool Number(HttpRequest request, string name, int fallback, out int value)
    {
        value = fallback;
        return !request.Query.TryGetValue(name, out var values) ||
            values.Count == 1 && int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Return a success payload or an existing safe catalog problem without protected input details.</summary>
    private static IResult Respond<T>(ReviewResult<T> outcome) where T : class =>
        outcome.Error is { } error ? ApiProblems.Error(error) : Results.Ok(outcome.Value);
}
