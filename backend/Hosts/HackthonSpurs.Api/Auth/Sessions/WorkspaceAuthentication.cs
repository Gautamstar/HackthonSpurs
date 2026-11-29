using System.Security.Claims;
using System.Text.Encodings.Web;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace HackthonSpurs.Api.Auth.Sessions;

/// <summary>Authenticate workspace requests by looking up the opaque session.</summary>
/// <param name="options">Framework scheme settings.</param>
/// <param name="logger">Framework authentication logger.</param>
/// <param name="encoder">Framework URL encoder.</param>
/// <param name="sessions">Read-only workspace session lookup.</param>
/// <param name="judges">Public evaluation grant settings.</param>
/// <param name="clock">Time source for enforcing the evaluation deadline.</param>
internal sealed class WorkspaceAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, IWorkspaceSessionLookup sessions, JudgeAccess judges, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Load the authenticated user and keep only the public account summary in request scope.</summary>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var evaluation = SessionTokens.IsJudge(Request);
        var grant = evaluation ? judges.At(clock.GetUtcNow()) : null;
        var user = await sessions.FindUserAsync(SessionTokens.Read(Request, grant?.Scope), Context.RequestAborted);
        if (user is null) return AuthenticateResult.NoResult();
        if (evaluation)
        {
            if (grant is null || user.Id != grant.AccountId || user.Role != Wire.ReaderRole ||
                judges.At(clock.GetUtcNow())?.Scope != grant.Scope)
                return AuthenticateResult.NoResult();
            user = user with { Role = Wire.JudgeRole };
        }
        Context.Features.Set(user);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, user.Role)], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    /// <summary>Respond to the supplied challenge with a JSON problem instead of a redirect.</summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        ApiProblems.Error(Errors.AuthenticationRequired).ExecuteAsync(Context);

    /// <summary>Respond to the supplied denial with a JSON problem instead of a redirect.</summary>
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        ApiProblems.Error(Errors.Forbidden).ExecuteAsync(Context);
}
