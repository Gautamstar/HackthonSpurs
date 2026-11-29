using System.Text.Json;

namespace HackthonSpurs.Documents.Persistence;

/// <summary>Store exact product ledger payloads as JSONB without exposing internal fingerprints on the wire.</summary>
internal static class ProductProofJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>Serialize the trusted product ledger value with deterministic model member names.</summary>
    internal static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Read a trusted versioned ledger payload returned from the product schema.</summary>
    internal static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Options)!;
}
