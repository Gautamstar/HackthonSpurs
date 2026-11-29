using System.Threading.RateLimiting;
using HackthonSpurs.Api.Auth.Sessions;
using HackthonSpurs.Api.Http;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Documents.Persistence;
using HackthonSpurs.Documents.Persistence.Commands;
using HackthonSpurs.Documents.Persistence.Queries;
using HackthonSpurs.Resources;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace HackthonSpurs.Api.Auth;

internal static class WorkspaceSecurity
{
    /// <summary>Register database-backed identity, default workspace authorization and sign-in throttling.</summary>
    /// <param name="services">Application services being configured.</param>
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = Policy.PasswordHashIterations);
        services.AddSingleton<IPasswordHasher<WorkspaceUser>, PasswordHasher<WorkspaceUser>>();
        services.AddSingleton<DummyCredential>();
        services.AddSingleton<JudgeAccess>();
        services.AddScoped<WorkspaceSessions>();
        services.AddScoped<IWorkspaceSessionLookup, PostgresWorkspaceSessionLookup>();
        services.AddScoped<WorkspaceAccountCommands>();
        services.AddScoped<IWorkspaceAccountWriter, PostgresWorkspaceAccountWriter>();
        services.AddScoped<IWorkspaceAccountReads, PostgresWorkspaceAccountReads>();
        services.AddAuthentication(Wire.WorkspaceScheme)
            .AddScheme<AuthenticationSchemeOptions, WorkspaceAuthentication>(Wire.WorkspaceScheme, _ => { });
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Wire.AdminRole, policy => policy.RequireAuthenticatedUser().RequireRole(Wire.AdminRole))
            .AddPolicy(Wire.JudgeWritePolicy, policy => policy.RequireAuthenticatedUser().RequireRole(Wire.AdminRole, Wire.JudgeRole));

        services.AddRateLimiter(options =>
        {
            options.AddPolicy(Wire.Login, LoginPartition);
            options.AddPolicy(Wire.Judge, LoginPartition);
            options.AddPolicy(Wire.JudgeUploadLimit, context => context.User.IsInRole(Wire.JudgeRole)
                ? RateLimitPartition.GetFixedWindowLimiter(Wire.JudgeRole, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Policy.JudgeUploadPermits,
                    Window = TimeSpan.FromHours(Policy.JudgeWindowHours),
                    QueueLimit = 0,
                    AutoReplenishment = true
                })
                : RateLimitPartition.GetNoLimiter(Wire.AdminRole));
            options.OnRejected = async (context, cancellation) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(delay.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                var error = context.HttpContext.User.IsInRole(Wire.JudgeRole)
                    ? Errors.JudgeUploadRateLimited : Errors.LoginRateLimited;
                await ApiProblems.Error(error).ExecuteAsync(context.HttpContext);
            };
        });
    }

    /// <summary>Throttle the login policy separately for the connection that carries the supplied request.</summary>
    private static RateLimitPartition<string> LoginPartition(HttpContext context) => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? string.Empty,
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Policy.LoginPermits,
            Window = TimeSpan.FromSeconds(Policy.LoginWindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
}
