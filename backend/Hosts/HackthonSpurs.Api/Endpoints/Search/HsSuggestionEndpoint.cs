using System.Text.Json;
using HackthonSpurs.Api.Classification;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Embeddings;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Search;

/// <summary>Bound the private, administrator-requested HS workflow; never publish or save a classification.</summary>
internal static class HsSuggestionEndpoint
{
    private sealed record Input(string? ProductId, string? ProductName, string? Query, int? TopK, string? Language);

    /// <summary>Attach the existing colleague-facing HS route to the deployed API host with administrator authorization.</summary>
    internal static void Map(WebApplication app) => app.MapPost(Wire.HsSuggestions, Suggest).RequireAuthorization(Wire.AdminRole);

    /// <summary>Validate the explicit query, retrieve bounded evidence and return only advisory results.</summary>
    private static async Task<IResult> Suggest(HttpRequest request, DocumentSearchService search, HsChatClient chat, CancellationToken ct)
    {
        if (!chat.Enabled) return ApiProblems.Error(Errors.HsUnavailable);
        if (!request.HasJsonContentType()) return ApiProblems.InvalidSearch();
        var buffer = new byte[Policy.MaxSearchBody + 1];
        var bytes = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
        if (bytes >= buffer.Length) return ApiProblems.TooLarge();
        Input? body;
        try { body = JsonSerializer.Deserialize<Input>(buffer.AsSpan(0, bytes), JsonSerializerOptions.Web); }
        catch (JsonException) { return ApiProblems.InvalidSearch(); }
        var id = body?.ProductId?.Trim();
        if (body is null || string.IsNullOrWhiteSpace(id) || id.Length > Policy.MaxQueryLength
            || body.ProductName?.Length > Policy.MaxQueryLength) return ApiProblems.InvalidSearch();
        var query = string.IsNullOrWhiteSpace(body.Query) ? (id + " " + body.ProductName).Trim() : body.Query.Trim();
        var count = body.TopK ?? Policy.DefaultTopK;
        if (query.Length > Policy.MaxQueryLength || query.Contains('\0') || count is < 1 or > Policy.MaxTopK)
            return ApiProblems.InvalidSearch();
        try
        {
            var result = await search.SearchAsync(query, count, null, ct);
            return Results.Ok(await chat.SuggestAsync(id, body.ProductName, body.Language, result.Results, ct));
        }
        catch (EmbeddingFailure ex) { return ApiProblems.Error(ex.Error); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        { return ApiProblems.Error(Errors.HsProviderFailed); }
    }
}
