namespace HackthonSpurs.Api.Classification;

/// <summary>Bounded audit chat configuration: one gateway, a primary model and an optional fallback model.</summary>
internal sealed class AuditChatSettings(string? url, string? key, string? primaryModel, string? fallbackModel)
{
    internal string? Url { get; } = url;
    internal string? Key { get; } = key;
    internal string? PrimaryModel { get; } = primaryModel;
    internal string? FallbackModel { get; } = fallbackModel;
}
