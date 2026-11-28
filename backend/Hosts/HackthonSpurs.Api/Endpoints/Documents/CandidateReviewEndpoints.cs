using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using HackthonSpurs.Api.Contracts;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Documents;

internal static class CandidateReviewEndpoints
{
    private static readonly JsonSerializerOptions StrictBody = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        NumberHandling = JsonNumberHandling.Strict
    };

    /// <summary>List one bounded page of assertions for id with the current decisions visible to the authenticated request.</summary>
    internal static async Task<IResult> List(string id, HttpRequest request, CandidateReviewQueries queries, CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var documentId)) return ApiProblems.InvalidId();
        if (!Number(request, Wire.ReviewOffset, 0, out int offset) ||
            !Number(request, Wire.ReviewLimit, Policy.DefaultReviewPage, out int limit))
            return ApiProblems.Error(Errors.InvalidReviewRequest);
        return Respond(await queries.ListAsync(documentId, offset, limit, ct));
    }

    /// <summary>Show the assertion and paged audit trail for id and assertionId using the current authenticated request.</summary>
    internal static async Task<IResult> Detail(string id, string assertionId, HttpRequest request,
        CandidateReviewQueries queries, CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var documentId)) return ApiProblems.InvalidId();
        if (!IsAssertionId(assertionId) || !Number(request, Wire.ReviewAfterVersion, 0, out int after) ||
            !Number(request, Wire.ReviewLimit, Policy.DefaultReviewPage, out int limit))
            return ApiProblems.Error(Errors.InvalidReviewRequest);
        return Respond(await queries.DetailAsync(new(documentId, assertionId), after, limit, ct));
    }

    /// <summary>Save one bounded decision for id and assertionId as the actual administrator of context.</summary>
    internal static async Task<IResult> Save(string id, string assertionId, HttpContext context,
        SaveCandidateReview command, CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var documentId)) return ApiProblems.InvalidId();
        if (!IsAssertionId(assertionId) || !context.Request.HasJsonContentType())
            return ApiProblems.Error(Errors.InvalidReviewRequest);
        if (context.Features.Get<UserView>() is not { } actor)
            return ApiProblems.Error(Errors.AuthenticationRequired);
        if (context.Request.ContentLength > Policy.MaxReviewBody)
            return ApiProblems.Error(Errors.ReviewBodyTooLarge);

        var buffer = new byte[Policy.MaxReviewBody + 1];
        ReviewDecisionInput? input;
        try
        {
            int size = await context.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
            if (size > Policy.MaxReviewBody) return ApiProblems.Error(Errors.ReviewBodyTooLarge);
            input = JsonSerializer.Deserialize<CandidateReviewRequest>(buffer.AsSpan(0, size), StrictBody)?.ToInput();
        }
        catch (JsonException)
        {
            return ApiProblems.Error(Errors.InvalidReviewRequest);
        }
        return input is null ? ApiProblems.Error(Errors.InvalidReviewRequest) :
            Respond(await command.ExecuteAsync(new(documentId, assertionId), actor.Id, input, ct));
    }

    /// <summary>Read one unsigned decimal query value named name, or use fallback if it is absent.</summary>
    private static bool Number(HttpRequest request, string name, int fallback, out int value)
    {
        value = fallback;
        return !request.Query.TryGetValue(name, out var values) ||
            values.Count == 1 && int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Check the assertionId wire format without accepting uppercase or non-ASCII digits.</summary>
    private static bool IsAssertionId(string assertionId) => assertionId.Length == Policy.ReviewDigestLength &&
        assertionId.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Return the review result or translate its safe catalog error without disclosing any source data.</summary>
    private static IResult Respond<T>(ReviewResult<T> result) where T : class =>
        result.Error is { } error ? ApiProblems.Error(error) : Results.Ok(result.Value);
}
