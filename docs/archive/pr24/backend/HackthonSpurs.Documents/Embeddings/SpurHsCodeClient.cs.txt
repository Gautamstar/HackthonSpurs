using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HackthonSpurs.Documents.Embeddings;

public sealed record SpurChatSettings(string BaseUrl, string ApiKey, string Model)
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(ApiKey) &&
        !string.IsNullOrWhiteSpace(Model);
}

public sealed record HsCodeSourceRef(
    Guid DocumentId,
    Guid ChunkId,
    string SourceName,
    string Locator,
    double MatchScore);

public sealed record HsCodeSuggestion(
    string Code,
    string Description,
    string Relation,
    double Confidence,
    string Provenance,
    string Reasoning,
    IReadOnlyList<HsCodeSourceRef> Sources);

public sealed record HsCodeSuggestionResponse(
    string ProductId,
    string Model,
    int RetrievedChunks,
    IReadOnlyList<string> Conflicts,
    IReadOnlyList<HsCodeSuggestion> Suggestions);

public sealed class SpurHsCodeClient(HttpClient http, SpurChatSettings settings)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string SystemPrompt =
        "You are a customs and trade-compliance assistant helping a human specialist classify manufactured goods under the Harmonized System (HS). " +
        "You NEVER make a final legal determination—you only suggest candidate 6-digit HS codes (format XXXX.XX) with reasoning for a human to confirm. " +
        "Analyze the provided document excerpts carefully: note material composition (steel vs aluminium vs rubber/mixed), essential character, end-use, and any existing HS codes mentioned in POs, invoices, or internal notes. " +
        "If two documents disagree on the HS code, explicitly report it in 'conflicts'. " +
        "Return ONLY valid JSON with this exact shape: " +
        "{\"conflicts\":[\"...\"],\"suggestions\":[{\"code\":\"7616.99\",\"description\":\"Other articles of aluminium\",\"relation\":\"exact|broader|narrower|partial\",\"confidence\":0.82,\"reasoning\":\"...\",\"sourceIndices\":[1,2]}]}";

    public bool IsConfigured => settings.IsConfigured;
    public string Model => settings.Model;

    public async Task<HsCodeSuggestionResponse> SuggestAsync(
        string productId,
        string? productName,
        IReadOnlyList<SemanticSearchHit> contextHits,
        string? language,
        CancellationToken ct)
    {
        if (!settings.IsConfigured)
            throw new SpurEmbeddingException(
                "hs_chat_not_configured",
                "SPUR chat/vision model is not configured. Set SPUR_CHAT_MODEL (or SPUR_VISION_MODEL) and API key in .env.",
                503);

        var langCode = language?.Trim().ToLowerInvariant();
        var prompt = new StringBuilder();
        prompt.AppendLine($"Product ID: {productId}");
        if (!string.IsNullOrWhiteSpace(productName))
            prompt.AppendLine($"Product Name: {productName}");
        if (langCode == "fr")
            prompt.AppendLine("Output Language: French (fr). Write every description, reasoning, and conflict message in clear French, keeping JSON keys and relation values ('exact', 'broader', 'narrower', 'partial') in English.");
        else if (langCode == "es")
            prompt.AppendLine("Output Language: Spanish (es). Write every description, reasoning, and conflict message in clear Spanish, keeping JSON keys and relation values ('exact', 'broader', 'narrower', 'partial') in English.");
        prompt.AppendLine();

        if (contextHits.Count == 0)
        {
            prompt.AppendLine("No indexed document excerpts were found yet. Suggest candidate HS codes based on the product name if possible, with low confidence, and note that supporting BOM/spec documents are missing.");
        }
        else
        {
            prompt.AppendLine("Retrieved document excerpts from the manufacturer's vault:");
            for (var i = 0; i < contextHits.Count; i++)
            {
                var hit = contextHits[i];
                var source = hit.SourceName ?? $"Document {hit.DocumentId:D}";
                prompt.AppendLine($"[{i + 1}] Source: {source} | Locator: {hit.Locator}");
                prompt.AppendLine(hit.Text);
                prompt.AppendLine();
            }
        }

        prompt.AppendLine("Return 1 to 3 candidate 6-digit HS codes with reasoning, conflicts (if any), and cited 1-based sourceIndices. Return JSON only.");

        var endpoint = $"{settings.BaseUrl.TrimEnd('/')}/chat/completions";
        var body = new
        {
            model = settings.Model,
            temperature = 0.1,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = prompt.ToString() }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(ct);
            if (detail.Length > 300) detail = detail[..300];
            throw new SpurEmbeddingException(
                "hs_suggestion_error",
                $"SPUR HS code suggestion failed ({(int)response.StatusCode}): {detail}",
                502);
        }

        var completion = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken: ct);
        var rawContent = completion?.Choices?.FirstOrDefault()?.Message?.Content?.Trim() ?? "";
        var json = ExtractJsonObject(rawContent);

        LlmHsPayload? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<LlmHsPayload>(json, JsonOptions);
        }
        catch (JsonException)
        {
            throw new SpurEmbeddingException(
                "hs_suggestion_parse_error",
                "The model returned an unexpected response format while suggesting HS codes.",
                502);
        }

        var conflicts = (parsed?.Conflicts ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .ToList();

        var suggestions = new List<HsCodeSuggestion>();
        foreach (var item in parsed?.Suggestions ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Code)) continue;
            var sources = new List<HsCodeSourceRef>();
            var seen = new HashSet<Guid>();

            foreach (var index in item.SourceIndices ?? [])
            {
                if (index >= 1 && index <= contextHits.Count)
                {
                    var hit = contextHits[index - 1];
                    if (seen.Add(hit.ChunkId))
                    {
                        sources.Add(new HsCodeSourceRef(
                            hit.DocumentId,
                            hit.ChunkId,
                            hit.SourceName ?? $"Document {hit.DocumentId:D}",
                            hit.Locator,
                            hit.Score));
                    }
                }
            }

            var relation = item.Relation?.Trim().ToLowerInvariant() switch
            {
                "exact" or "broader" or "narrower" or "partial" => item.Relation.Trim().ToLowerInvariant(),
                _ => "partial"
            };

            suggestions.Add(new HsCodeSuggestion(
                item.Code.Trim(),
                item.Description?.Trim() ?? "Candidate HS heading",
                relation,
                Math.Round(Math.Clamp(item.Confidence, 0.0, 1.0), 2),
                "ai_suggested",
                item.Reasoning?.Trim() ?? "",
                sources));
        }

        return new HsCodeSuggestionResponse(productId, settings.Model, contextHits.Count, conflicts, suggestions);
    }

    private static string ExtractJsonObject(string raw)
    {
        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start >= 0 && end > start)
            return raw[start..(end + 1)];
        return raw;
    }

    private sealed class ChatCompletionResponse
    {
        [JsonPropertyName("choices")]
        public List<ChatChoice>? Choices { get; set; }
    }

    private sealed class ChatChoice
    {
        [JsonPropertyName("message")]
        public ChatMessage? Message { get; set; }
    }

    private sealed class ChatMessage
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }

    private sealed class LlmHsPayload
    {
        public List<string>? Conflicts { get; set; }
        public List<LlmHsSuggestion>? Suggestions { get; set; }
    }

    private sealed class LlmHsSuggestion
    {
        public string? Code { get; set; }
        public string? Description { get; set; }
        public string? Relation { get; set; }
        public double Confidence { get; set; }
        public string? Reasoning { get; set; }
        public List<int>? SourceIndices { get; set; }
    }
}
