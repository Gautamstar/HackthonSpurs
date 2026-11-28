using HackthonSpurs.Resources;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HackthonSpurs.Documents.Storage;

/// <summary>Resolve native PostgreSQL connection strings or managed PostgreSQL URLs at both host boundaries.</summary>
public static class DocumentConnections
{
    /// <summary>Prefer the configured runtime connection, then a managed pooled or direct URL.</summary>
    public static string Runtime(IConfiguration config)
    {
        foreach (var raw in new[] { config.GetConnectionString(SettingNames.DocumentConnection),
            config[SettingNames.DbPooledUrl], config[SettingNames.DbUrl] })
            if (!string.IsNullOrWhiteSpace(raw)) return Normalize(raw);
        throw new InvalidOperationException(ResourceText.ConnectionRequired);
    }

    /// <summary>Convert a managed URL without logging credentials or downgrading server certificate validation.</summary>
    public static string Normalize(string raw)
    {
        var text = raw.Trim();
        if (!text.StartsWith(Wire.PostgresUrl, StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith(Wire.PostgresShortUrl, StringComparison.OrdinalIgnoreCase)) return text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Host.Length == 0 || uri.Fragment.Length != 0)
            throw new InvalidOperationException(ResourceText.ConnectionRequired);
        var user = uri.UserInfo.Split(':', 2);
        if (user.Length != 2 || user[0].Length == 0 || uri.AbsolutePath.Length < 2)
            throw new InvalidOperationException(ResourceText.ConnectionRequired);
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.IdnHost.Trim('[', ']'), Port = uri.Port <= 0 ? 5432 : uri.Port,
            Username = Uri.UnescapeDataString(user[0]), Password = Uri.UnescapeDataString(user[1]),
            Database = Uri.UnescapeDataString(uri.AbsolutePath[1..]), SslMode = SslMode.VerifyFull
        }.ConnectionString;
    }
}
