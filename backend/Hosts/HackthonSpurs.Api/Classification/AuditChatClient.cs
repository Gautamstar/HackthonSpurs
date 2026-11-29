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
        catch (Exception ex) when (!ct.IsCancellationRequested && IsProviderFailure(ex))
        {
            if (settings.FallbackModel is null || settings.FallbackModel == settings.PrimaryModel) throw;
            var findings = await AskAsync(settings.FallbackModel, claim, language, hits, ct);
            return Result(claim, settings.FallbackModel, true, hits.Count, findings);
        }
    }

    /// <summary>Send only the explicit claim and retrieved chunks to one model, then validate its reply.</summary>
    /// <param name="model">One configured model identifier.</param>
    /// <param name="claim">Administrator's current claim.</param>
    /// <param name="language">Optional response language code.</param>
    /// <param name="hits">Server-selected OCR excerpts in citation order.</param>
    /// <param name="ct">Request cancellation token.</param>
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

    /// <summary>Extract evidence text from a string, excerpt object or top-level list of these shapes.</summary>
    /// <param name="evidence">Untrusted evidence shape from the model reply.</param>
    private static string EvidenceText(JsonElement evidence) => evidence.ValueKind == JsonValueKind.Array
        ? string.Join(' ', evidence.EnumerateArray().Select(EvidenceItem))
        : EvidenceItem(evidence);

    /// <summary>Read only string text, without interpreting provider objects as executable or guaranteed evidence.</summary>
    /// <param name="item">A single model-returned string or excerpt object.</param>
    private static string EvidenceItem(JsonElement item)
    {
        if (item.ValueKind == JsonValueKind.Object)
        {
            if (item.TryGetProperty(AuditWire.Excerpt, out var excerpt) && excerpt.ValueKind == JsonValueKind.String)
                return excerpt.GetString() ?? string.Empty;
            item.TryGetProperty(WireFields.Text, out item);
        }
        return item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : string.Empty;
    }

    /// <summary>Accept supported advisory findings that identify real retrieved sources by their exact index.</summary>
    /// <param name="raw">Untrusted model findings.</param>
    /// <param name="hits">Ordered server-selected excerpts.</param>
    private static List<object> Validate(Finding?[] raw, IReadOnlyList<SemanticSearchHit> hits)
    {
        var findings = new List<object>();
        foreach (var item in raw.OfType<Finding>())
        {
            if (findings.Count == Policy.MaxAuditFindings) break;
            var evidence = EvidenceText(item.Evidence);
            if (item.Kind is not (AuditWire.Conflict or AuditWire.MissingEvidence or AuditWire.Mismatch or AuditWire.Stale)) continue;
            if (string.IsNullOrWhiteSpace(item.Claim) || string.IsNullOrWhiteSpace(evidence)) continue;
            if (item.Claim.Length > Policy.MaxQueryLength || evidence.Length > Policy.MaxQueryLength ||
                item.Reasoning?.Length > Policy.MaxQueryLength) continue;
            var indices = (item.SourceIndices ?? []).Distinct().ToArray();
            if (indices.Length == 0 || indices.Any(i => i < 1 || i > hits.Count)) continue;
            var sources = indices.Select(i => hits[i - 1])
                .Select(h => new { h.DocumentId, h.ChunkId, sourceName = h.SourceName ?? "", h.Locator, matchScore = h.Score }).ToArray();
            if (sources.Length == 0) continue;
            findings.Add(new { item.Kind, claim = item.Claim, evidence, confidence = Math.Clamp(item.Confidence ?? 0, 0, 1),
                reasoning = item.Reasoning ?? "", provenance = AuditWire.Advisory, sources });
        }
        return findings;
    }

    /// <summary>Package an advisory response, without persisting findings or approval.</summary>
    /// <param name="claim">Claim actually requested by the administrator.</param>
    /// <param name="model">Model attempted if available.</param>
    /// <param name="usedFallback">Whether the primary call failed before the fallback.</param>
    /// <param name="retrieved">Number of ordered server-selected excerpts.</param>
    /// <param name="findings">Validated advisory findings with explicit server-resolved citations.</param>
    private static object Result(string claim, string? model, bool usedFallback, int retrieved, List<object> findings) =>
        new { claim, model, usedFallback, retrievedChunks = retrieved, findings };

    /// <summary>Identify retryable transport or response errors, not administrator request cancellation.</summary>
    /// <param name="ex">Failure from one provider attempt.</param>
    private static bool IsProviderFailure(Exception ex) =>
        ex is HttpRequestException or JsonException or InvalidDataException or TimeoutException or OperationCanceledException;
}
