using System.Net.Http.Headers;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Classification;

/// <summary>Adapt the optional SPUR chat provider to advisory audit findings with a primary-to-fallback model chain.</summary>
internal sealed class AuditChatClient(HttpClient http, AuditChatSettings settings)
{
    private sealed record ChoiceBody(string? Content);
    private sealed record Choice(ChoiceBody? Message);
    private sealed record Reply(Choice?[]? Choices);
    private sealed record Finding(string? Kind, string? Claim, JsonElement Evidence, double? Confidence, string? Reasoning, int[]? SourceIndices);
    private sealed record Payload(Finding?[]? Findings, string? Kind, string? Claim, JsonElement Evidence, double? Confidence, string? Reasoning, int[]? SourceIndices);

    internal bool Enabled => settings.Url is not null;

    /// <summary>Ask the primary model for cited findings; retry once on the fallback model when the primary fails.</summary>
    /// <param name="claim">Claim under audit, supplied by an administrator.</param>
    /// <param name="language">Requested response language code.</param>
    /// <param name="hits">Retrieved excerpts the findings may cite; empty means no call is made.</param>
    /// <param name="ct">Request cancellation token.</param>
    internal async Task<object> SuggestAsync(string claim, string? language, IReadOnlyList<SemanticSearchHit> hits, CancellationToken ct)
    {
        if (hits.Count == 0 || settings.PrimaryModel is null)
            return Result(claim, settings.PrimaryModel, false, hits.Count, []);
        try
        {
            var findings = await AskAsync(settings.PrimaryModel, claim, language, hits, ct);
            return Result(claim, settings.PrimaryModel, false, hits.Count, findings);
        }
        catch (Exception ex) when (IsProviderFailure(ex) && !ct.IsCancellationRequested)
        {
            if (settings.FallbackModel is null || settings.FallbackModel == settings.PrimaryModel) throw;
            var findings = await AskAsync(settings.FallbackModel, claim, language, hits, ct);
            return Result(claim, settings.FallbackModel, true, hits.Count, findings);
        }
    }

    private async Task<List<object>> AskAsync(string model, string claim, string? language,
        IReadOnlyList<SemanticSearchHit> hits, CancellationToken ct)
    {
        var input = JsonSerializer.Serialize(new { claim, language = language is HsWire.French or HsWire.Spanish ? language : HsWire.English,
            excerpts = hits.Select((h, i) => new { index = i + 1, h.Text, h.Locator }) });
        using var req = new HttpRequestMessage(HttpMethod.Post, settings.Url)
        {
            Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new { model, max_tokens = Policy.MaxChatTokens, messages = new[] {
                new { role = HsWire.SystemRole, content = ResourceText.AuditPrompt }, new { role = HsWire.UserRole, content = input } } }))
        };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(Media.Json);
        req.Headers.Authorization = new AuthenticationHeaderValue(Wire.Bearer, settings.Key);
        using var res = await http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        var reply = await res.Content.ReadFromJsonAsync<Reply>(cancellationToken: ct);
        var text = reply?.Choices?.FirstOrDefault()?.Message?.Content ?? throw new JsonException();
        var payload = ParsePayload(text);
        var raw = payload.Findings ?? (payload.Kind is null ? null : [new Finding(payload.Kind, payload.Claim, payload.Evidence, payload.Confidence, payload.Reasoning, payload.SourceIndices)]);
        if (raw is null) throw new JsonException();
        return Validate(raw, hits);
    }

    /// <summary>Extract the JSON object from a reply that may be fenced or surrounded by prose.</summary>
    /// <param name="text">Raw assistant message content.</param>
    private static Payload ParsePayload(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) throw new JsonException();
        var payload = JsonSerializer.Deserialize<Payload>(text.AsSpan(start, end - start + 1), JsonSerializerOptions.Web);
        return payload ?? throw new JsonException();
    }

    /// <summary>Render model evidence as plain text whether it arrived as a string, an excerpt array, or an object.</summary>
    /// <param name="evidence">Evidence element from the model reply.</param>
    private static string EvidenceText(JsonElement evidence) => evidence.ValueKind switch
    {
        JsonValueKind.String => evidence.GetString() ?? "",
        JsonValueKind.Array => string.Join(" ", evidence.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Object
            ? (e.TryGetProperty("excerpt", out var x) ? x.GetString() : e.TryGetProperty("text", out var y) ? y.GetString() : e.GetRawText()) ?? ""
            : e.GetString() ?? "")),
        JsonValueKind.Object => evidence.TryGetProperty("excerpt", out var x) ? x.GetString() ?? "" : evidence.GetRawText(),
        _ => "",
    };

    private static List<object> Validate(Finding?[] raw, IReadOnlyList<SemanticSearchHit> hits)
    {
        var findings = new List<object>();
        foreach (var item in raw.OfType<Finding>())
        {
            if (findings.Count == Policy.MaxAuditFindings) break;
            var evidence = EvidenceText(item.Evidence);
            if (item.Kind is not (AuditWire.Conflict or AuditWire.MissingEvidence or AuditWire.Mismatch or AuditWire.Stale)) continue;
            if (string.IsNullOrWhiteSpace(item.Claim) || string.IsNullOrWhiteSpace(evidence)) continue;
            if (item.Claim.Length > Policy.MaxQueryLength || evidence.Length > Policy.MaxQueryLength) continue;
            var indices = (item.SourceIndices ?? []).Distinct().Where(i => i > 0 && i <= hits.Count).ToArray();
            if (indices.Length == 0)
                indices = hits.Select((h, i) => (h, i)).Where(x => evidence.Contains(x.h.Locator, StringComparison.Ordinal))
                    .Select(x => x.i + 1).ToArray();
            var sources = indices.Select(i => hits[i - 1])
                .Select(h => new { h.DocumentId, h.ChunkId, sourceName = h.SourceName ?? "", h.Locator, matchScore = h.Score }).ToArray();
            if (sources.Length == 0) continue;
            findings.Add(new { item.Kind, claim = item.Claim, evidence, confidence = Math.Clamp(item.Confidence ?? 0, 0, 1),
                reasoning = item.Reasoning ?? "", provenance = AuditWire.Advisory, sources });
        }
        return findings;
    }

    private static object Result(string claim, string? model, bool usedFallback, int retrieved, List<object> findings) =>
        new { claim, model, usedFallback, retrievedChunks = retrieved, findings };

    private static bool IsProviderFailure(Exception ex) =>
        ex is HttpRequestException or JsonException or InvalidDataException or TimeoutException;
}
