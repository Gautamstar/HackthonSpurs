using System.Globalization;
using HackthonSpurs.Api.Endpoints.Products;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Api.Auth;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Documents;

/// <summary>Expose one authenticated proof case and authorize one explicit reviewer intent per POST.</summary>
internal static class ProofCaseEndpoints
{
    /// <summary>Register protected exact case endpoints under the existing document group.</summary>
    internal static void Map(RouteGroupBuilder documents)
    {
        documents.MapGet(ProofCaseWire.Route, ReadAsync).RequireAuthorization();
        documents.MapPost(ProofCaseWire.Route, SaveAsync).RequireAuthorization(Wire.JudgeWritePolicy).WithMetadata(new JudgeWrite());
    }

    /// <summary>Resolve the exact URL operands and read the case without changing proof state.</summary>
    private static async Task<IResult> ReadAsync(string id, HttpRequest request, ProofCaseQueries query, CancellationToken ct)
    {
        if (!Selectors(id, request.Query, out var target, out var source)) return ApiProblems.Error(Errors.InvalidProofCase);
        var result = await query.ExecuteAsync(target!, source, ct);
        return result.Error is { } error ? ApiProblems.Error(error) : Results.Ok(result.Value);
    }

    /// <summary>Accept a bounded strict JSON action only from the verified actor in this HTTP exchange.</summary>
    private static Task<IResult> SaveAsync(string id, HttpContext context, SaveProofCaseAction command, CancellationToken ct)
    {
        if (!Selectors(id, context.Request.Query, out var target, out var source))
            return Task.FromResult<IResult>(ApiProblems.Error(Errors.InvalidProofCase));
        return ProductLineEndpoints.RunBodyAsync<ProofCaseActionInput, ProofCaseEvent>(context,
            (input, actor, token) => command.ExecuteAsync(target!, source, input, actor, token), ct);
    }

    /// <summary>Accept only one exact target and either every counterpart coordinate or no counterpart.</summary>
    private static bool Selectors(string id, IQueryCollection query, out ProofCaseSelector? target, out ProofCaseSelector? source)
    {
        target = source = null;
        if (query.Any(item => item.Value.Count != 1 || item.Key is not (ObservationDetail.RowKey or ObservationDetail.Version
                or ProofCaseWire.SourceDocumentId or ProofCaseWire.SourceProjectionVersion or ProofCaseWire.SourceRowKey)) ||
            !Select(id, Text(query, ObservationDetail.Version), Text(query, ObservationDetail.RowKey), out target))
            return false;
        if (query.Count == 2) return true;
        return query.Count == 5 && Select(Text(query, ProofCaseWire.SourceDocumentId), Text(query, ProofCaseWire.SourceProjectionVersion),
            Text(query, ProofCaseWire.SourceRowKey), out source);
    }

    /// <summary>Parse a positive projection generation, canonical UUID and bounded decoded row selector.</summary>
    private static bool Select(string? id, string? version, string? key, out ProofCaseSelector? selector)
    {
        selector = null;
        if (!Guid.TryParseExact(id, "D", out var receipt) || key is null ||
            !int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return false;
        selector = new(receipt, value, key);
        return true;
    }

    /// <summary>Read the single query value identified by name when the parsed query contains it.</summary>
    private static string? Text(IQueryCollection query, string name) =>
        query.TryGetValue(name, out var values) ? values[0] : null;
}
