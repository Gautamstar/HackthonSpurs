using System.Security.Cryptography;
using System.Text;
using HackthonSpurs.Resources;
using Microsoft.AspNetCore.WebUtilities;

namespace HackthonSpurs.Api.Auth.Sessions;

internal static class SessionTokens
{
    /// <summary>Generate an opaque cookie token with 256 bits of cryptographic randomness.</summary>
    public static string Create() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(Policy.SessionTokenBytes));

    /// <summary>Return the lookup digest for the supplied HTTP request's well-formed cookie.</summary>
    /// <param name="request">Request carrying the workspace cookie.</param>
    /// <param name="judgeScope">Active grant namespace; absent for ordinary account operations.</param>
    public static string? Read(HttpRequest request, string? judgeScope = null)
    {
        if (!request.Cookies.TryGetValue(Wire.WorkspaceCookie, out var token)) return null;
        if (IsJudge(request))
            return judgeScope is not null && IsValid(token[Wire.JudgeSessionPrefix.Length..])
                ? Digest(string.Concat(judgeScope, token)) : null;
        return IsValid(token) ? Digest(token) : null;
    }

    /// <summary>Identify the evaluation namespace on the supplied request's cookie.</summary>
    public static bool IsJudge(HttpRequest request) =>
        request.Cookies.TryGetValue(Wire.WorkspaceCookie, out var token) &&
        token.StartsWith(Wire.JudgeSessionPrefix, StringComparison.Ordinal);

    /// <summary>Check the supplied token's expected length and URL-safe alphabet.</summary>
    private static bool IsValid(string token) => token.Length == Policy.SessionTokenLength &&
        token.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    /// <summary>Derive the stable server-side digest of the supplied opaque token.</summary>
    public static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    /// <summary>Set the supplied response's new opaque session token and fixed expiry.</summary>
    public static void Issue(HttpContext context, string token, DateTimeOffset expiresAt)
    {
        var options = Options(context.Request);
        options.Expires = expiresAt;
        options.Secure |= token.StartsWith(Wire.JudgeSessionPrefix, StringComparison.Ordinal);
        context.Response.Cookies.Append(Wire.WorkspaceCookie, token, options);
    }

    /// <summary>Clear the workspace cookie in the supplied HTTP response.</summary>
    public static void Clear(HttpContext context)
    {
        var options = Options(context.Request);
        options.Secure |= IsJudge(context.Request);
        context.Response.Cookies.Delete(Wire.WorkspaceCookie, options);
    }

    /// <summary>Apply same-origin HTTP settings, using Secure for an HTTPS request.</summary>
    private static CookieOptions Options(HttpRequest request) => new()
    {
        Path = "/", HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = request.IsHttps, IsEssential = true
    };
}
