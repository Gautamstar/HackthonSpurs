using System.Globalization;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Auth;

/// <summary>Read the explicitly configured window for a public evaluation on a dedicated test installation.</summary>
/// <param name="configuration">API settings containing the evaluator account ID and UTC opening time.</param>
internal sealed class JudgeAccess(IConfiguration configuration)
{
    /// <summary>Return the current grant only when both settings are valid and the window is open.</summary>
    /// <param name="now">Current time from the server clock.</param>
    public JudgeGrant? At(DateTimeOffset now)
    {
        var opening = configuration[SettingNames.PublicJudgeWindowStartsUtc];
        if (!Guid.TryParseExact(configuration[SettingNames.PublicJudgeAccountId], "D", out var accountId)
            || accountId == Guid.Empty
            || !DateTimeOffset.TryParseExact(opening, Wire.JudgeUtcFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var starts)
            || starts > now || now - starts >= TimeSpan.FromHours(Policy.JudgeWindowHours))
            return null;

        return new(accountId, starts.AddHours(Policy.JudgeWindowHours), string.Concat(accountId.ToString("D"), opening));
    }
}

/// <summary>Identify the evaluation account, absolute deadline and grant-specific cookie namespace.</summary>
internal sealed record JudgeGrant(Guid AccountId, DateTimeOffset ExpiresAt, string Scope);
