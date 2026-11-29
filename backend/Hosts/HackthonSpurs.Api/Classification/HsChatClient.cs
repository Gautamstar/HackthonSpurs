using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Classification;

internal sealed class HsChatSettings(string? url, string? key, string? model)
{
    internal string? Url { get; } = url;
    internal string? Key { get; } = key;
    internal string? Model { get; } = model;
}

/// <summary>Adapt the optional chat provider to the existing HS screen. Only application hits can become citations.</summary>
internal sealed class HsChatClient(HttpClient http, HsChatSettings settings)
{
    private sealed record ChoiceBody(string? Content);
    private sealed record Choice(ChoiceBody? Message);
    private sealed record Reply(Choice?[]? Choices);
    private sealed record Suggestion(string? Code, string? Description, string? Relation, double Confidence, string? Reasoning, int[]? SourceIndices);
    private sealed record Payload(string?[]? Conflicts, Suggestion?[]? Suggestions);
    internal bool Enabled => settings.Url is not null;

    /// <summary>Ask for advisory HS candidates from the supplied hits. No evidence means no chat call and no speculative result.</summary>
    internal async Task<object> SuggestAsync(string productId, string? productName, string? language,
        IReadOnlyList<SemanticSearchHit> hits, CancellationToken ct)
    {
        var suggestions = new List<object>();
        var conflicts = Array.Empty<string>();
        if (hits.Count != 0)
        {
            var input = JsonSerializer.Serialize(new { productId, productName, language = language is HsWire.French or HsWire.Spanish ? language : HsWire.English,
                excerpts = hits.Select((h, i) => new { index = i + 1, h.Text, h.Locator }) });
            using var req = new HttpRequestMessage(HttpMethod.Post, settings.Url)
            {
                Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new { model = settings.Model, max_tokens = Policy.MaxChatTokens, messages = new[] {
                    new { role = HsWire.SystemRole, content = ResourceText.HsPrompt }, new { role = HsWire.UserRole, content = input } } }))
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue(Media.Json);
            req.Headers.Authorization = new AuthenticationHeaderValue(Wire.Bearer, settings.Key);
            using var res = await http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            var reply = await res.Content.ReadFromJsonAsync<Reply>(cancellationToken: ct);
            var text = reply?.Choices?.FirstOrDefault()?.Message?.Content ?? throw new JsonException();
            var payload = JsonSerializer.Deserialize<Payload>(text, JsonSerializerOptions.Web);
            if (payload?.Suggestions is null) throw new JsonException();
            conflicts = (payload.Conflicts ?? []).OfType<string>().Take(8).ToArray();
            foreach (var item in payload.Suggestions.OfType<Suggestion>())
            {
                if (suggestions.Count == 3) break;
                if (item.Code is null || !Regex.IsMatch(item.Code, HsWire.CodePattern)
                    || item.Relation is not (HsWire.Exact or HsWire.Broader or HsWire.Narrower or HsWire.Partial)) continue;
                var sources = (item.SourceIndices ?? []).Distinct().Where(i => i > 0 && i <= hits.Count).Select(i => hits[i - 1])
                    .Select(h => new { h.DocumentId, h.ChunkId, sourceName = h.SourceName ?? "", h.Locator, matchScore = h.Score }).ToArray();
                if (sources.Length == 0) continue;
                suggestions.Add(new { item.Code, description = item.Description ?? "", item.Relation, confidence = Math.Clamp(item.Confidence, 0, 1),
                    reasoning = item.Reasoning ?? "", provenance = HsWire.Suggested, sources });
            }
        }
        return new { productId, model = settings.Model, retrievedChunks = hits.Count, conflicts, suggestions };
    }
}
