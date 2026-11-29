using HackthonSpurs.Api.Classification;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Composition;

/// <summary>Configure the optional audit adapter separately from OCR, indexing and HS suggestions.</summary>
internal static class AuditChatComposition
{
    /// <summary>Register an inert client by default; the GLM primary and Gemma fallback require explicit opt-in.</summary>
    /// <param name="builder">API builder supplying configuration and hosting settings.</param>
    internal static void Register(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        string? url = null, token = null, primary = null, fallback = null;
        if (config.GetValue<bool>(SettingNames.AuditEnabled))
        {
            var gateway = (config[SettingNames.HsBase] ?? ServiceDefaults.Gateway).TrimEnd('/');
            token = config[SettingNames.HsKey];
            primary = config[SettingNames.AuditPrimaryModel] ?? ServiceDefaults.AuditPrimaryModel;
            fallback = config[SettingNames.AuditFallbackModel] ?? ServiceDefaults.AuditFallbackModel;
            if ((gateway != ServiceDefaults.Gateway && !(builder.Environment.IsEnvironment(SettingNames.TestingEnvironment)
                    && gateway == ServiceDefaults.TestGateway)) || string.IsNullOrWhiteSpace(token) || token.Length > Policy.MaxKeyLength
                || string.IsNullOrWhiteSpace(primary) || primary.Length > Policy.MaxModelLength
                || (fallback is not null && fallback.Length > Policy.MaxModelLength))
                throw new InvalidOperationException(ResourceText.InvalidEmbedConfiguration);
            url = gateway + ServiceDefaults.HsChatPath;
        }
        builder.Services.AddSingleton(new AuditChatSettings(url, token, primary, fallback));
        builder.Services.AddHttpClient<AuditChatClient>(http =>
        {
            http.Timeout = TimeSpan.FromSeconds(Policy.ChatSeconds);
            http.MaxResponseContentBufferSize = Policy.MaxEmbedReply;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            { AllowAutoRedirect = false, UseProxy = false, UseCookies = false });
    }
}
