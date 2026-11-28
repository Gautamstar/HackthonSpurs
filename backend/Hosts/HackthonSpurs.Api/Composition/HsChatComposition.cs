using HackthonSpurs.Api.Classification;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Composition;

/// <summary>Configure the optional HS adapter separately from document OCR and indexing.</summary>
internal static class HsChatComposition
{
    /// <summary>Register an inert client by default; require explicit opt-in and an allowed destination before using excerpts.</summary>
    internal static void Register(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        string? url = null, token = null, model = null;
        if (config.GetValue<bool>(SettingNames.HsEnabled))
        {
            var gateway = (config[SettingNames.HsBase] ?? ServiceDefaults.Gateway).TrimEnd('/');
            model = config[SettingNames.HsModel]; token = config[SettingNames.HsKey];
            if ((gateway != ServiceDefaults.Gateway && !(builder.Environment.IsEnvironment(SettingNames.TestingEnvironment)
                    && gateway == ServiceDefaults.TestGateway)) || string.IsNullOrWhiteSpace(token) || token.Length > Policy.MaxKeyLength
                || string.IsNullOrWhiteSpace(model) || model.Length > Policy.MaxQueryLength)
                throw new InvalidOperationException(ResourceText.InvalidEmbedConfiguration);
            url = gateway + ServiceDefaults.HsChatPath;
        }
        builder.Services.AddSingleton(new HsChatSettings(url, token, model));
        builder.Services.AddHttpClient<HsChatClient>(http =>
        {
            http.Timeout = TimeSpan.FromSeconds(Policy.ProviderSeconds);
            http.MaxResponseContentBufferSize = Policy.MaxEmbedReply;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            { AllowAutoRedirect = false, UseProxy = false, UseCookies = false });
    }
}
