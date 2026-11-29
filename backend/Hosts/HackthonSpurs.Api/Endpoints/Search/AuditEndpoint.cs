using System.Text.Json;
using HackthonSpurs.Api.Classification;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Embeddings;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Search;

/// <summary>Expose the optional advisory audit route; findings are never saved, published or treated as verdicts.</summary>
internal static class AuditEndpoint
{
    private sealed record Input(string? Claim, string? Query, int? TopK, string? Language);

    /// <summary>Attach the administrator-only audit route to the deployed API host.</summary>
    /// <param name="app">Application builder receiving the route.</param>
    internal static void Map(WebApplication app) => app.MapPost(Wire.AuditSuggestions, Suggest).RequireAuthorization(Wire.AdminRole);

    /// <summary>Validate the claim, retrieve bounded evidence and return only cited advisory findings.</summary>
    /// <param name="request">HTTP request carrying the bounded JSON body.</param>
    /// <param name="search">Semantic search over indexed excerpts.</param>
    /// <param name="chat">Optional audit chat client with model fallback.</param>
    /// <param name="ct">Request cancellation token.</param>
    private static async Task<IResult> Suggest(HttpRequest request, DocumentSearchService search, AuditChatClient chat, CancellationToken ct)
    {
        if (!chat.Enabled) return ApiProblems.Error(Errors.AuditUnavailable);
        if (!request.HasJsonContentType()) return ApiProblems.InvalidSearch();
        var buffer = new byte[Policy.MaxSearchBody + 1];
        var bytes = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
        if (bytes >= buffer.Length) return ApiProblems.TooLarge();
        Input? body;
        try { body = JsonSerializer.Deserialize<Input>(buffer.AsSpan(0, bytes), JsonSerializerOptions.Web); }
        catch (JsonException) { return ApiProblems.InvalidSearch(); }
        var claim = body?.Claim?.Trim();
        if (body is null || string.IsNullOrWhiteSpace(claim) || claim.Length > Policy.MaxQueryLength || claim.Contains('\0'))
            return ApiProblems.InvalidSearch();
        var query = string.IsNullOrWhiteSpace(body.Query) ? claim : body.Query.Trim();
        var count = body.TopK ?? Policy.DefaultTopK;
        if (query.Length > Policy.MaxQueryLength || query.Contains('\0') || count is < 1 or > Policy.MaxTopK)
            return ApiProblems.InvalidSearch();
        try
        {
            var result = await search.SearchAsync(query, count, null, ct);
            return Results.Ok(await chat.SuggestAsync(claim, body.Language, result.Results, ct));
        }
        catch (EmbeddingFailure ex) { return ApiProblems.Error(ex.Error); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or TimeoutException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        { return ApiProblems.Error(Errors.AuditProviderFailed); }
    }
}
