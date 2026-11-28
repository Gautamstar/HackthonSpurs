using HackthonSpurs.Resources;
using Microsoft.Net.Http.Headers;

namespace HackthonSpurs.Api.Http;

/// <summary>Render a safe catalog error using only this request's language preferences.</summary>
/// <param name="error">Entry supplying the stable status, code and default title.</param>
internal sealed class PublicProblem(BackendError error) : IResult
{
    /// <summary>Write the localized Problem Details and language metadata to the given HTTP exchange.</summary>
    public Task ExecuteAsync(HttpContext context)
    {
        var language = ProblemLanguage.Select(context.Request.Headers.AcceptLanguage);
        context.Response.Headers.ContentLanguage = language;
        context.Response.Headers.AppendCommaSeparatedValues(HeaderNames.Vary, HeaderNames.AcceptLanguage);
        return Results.Problem(statusCode: error.HttpStatus, title: PublicLanguages.Title(error, language),
            extensions: new Dictionary<string, object?> { [Wire.Code] = error.Code }).ExecuteAsync(context);
    }
}
