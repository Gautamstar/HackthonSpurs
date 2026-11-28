using HackthonSpurs.Api.Auth;
using HackthonSpurs.Api.Auth.Accounts;
using HackthonSpurs.Api.Storage;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Documents.Embeddings;
using HackthonSpurs.Documents.Persistence;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Documents.Persistence.Commands;
using HackthonSpurs.Documents.Persistence.Queries;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HackthonSpurs.Api.Composition;

internal static class ApiComposition
{
    /// <summary>Register document use cases, storage, persistence and workspace authentication.</summary>
    /// <param name="builder">API builder supplying services, configuration and hosting settings.</param>
    internal static void Register(WebApplicationBuilder builder)
    {
        var rawConnection = builder.Configuration.GetConnectionString(SettingNames.DocumentConnection);
        if (string.IsNullOrWhiteSpace(rawConnection))
            rawConnection = builder.Configuration["DATABASE_URL_POOLED"];
        if (string.IsNullOrWhiteSpace(rawConnection))
            rawConnection = builder.Configuration["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(rawConnection))
            throw new InvalidOperationException(ResourceText.ConnectionRequired);
        var connection = NormalizeConnectionString(rawConnection);
        var maxBytes = string.IsNullOrEmpty(builder.Configuration[SettingNames.MaxFileBytes])
            ? Policy.MaxDocumentBytes : builder.Configuration.GetValue<long>(SettingNames.MaxFileBytes);
        var root = builder.Configuration[SettingNames.StorageRoot];
        if (maxBytes is <= 0 or > Policy.MaxStorageBytes || string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new InvalidOperationException(ResourceText.StorageInvalid);

        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxBytes + Policy.MultipartOverhead); // includes multipart framing
        builder.Services.AddDbContext<DocumentsDb>(options => options.UseNpgsql(connection, npgsql => npgsql.UseVector()));
        var s3Settings = new S3StorageSettings(
            builder.Configuration["AWS_ENDPOINT_URL_S3"] ?? "",
            builder.Configuration["AWS_ACCESS_KEY_ID"] ?? "",
            builder.Configuration["AWS_SECRET_ACCESS_KEY"] ?? "",
            builder.Configuration["AWS_REGION"] ?? "us-east-2",
            builder.Configuration["S3_BUCKET"] ?? "originals");

        builder.Services.AddSingleton(new StorageSettings(root, maxBytes));
        builder.Services.AddSingleton(s3Settings);
        builder.Services.AddSingleton<S3ObjectStorage>();
        builder.Services.AddSingleton<IOriginalStaging, OriginalStore>();
        builder.Services.AddScoped<AcceptDocumentHandler>();
        var enqueueMirror = builder.Configuration.GetValue<bool>(SettingNames.MirrorEnqueue);
        builder.Services.AddScoped<IDocumentAdmissions>(sp =>
            new PostgresDocumentAdmissions(sp.GetRequiredService<DocumentsDb>(), enqueueMirror));
        builder.Services.AddScoped<IDocumentReads, PostgresDocumentReads>();
        builder.Services.AddScoped<ExtractEvidenceCandidates>();
        builder.Services.AddScoped<ReviewSources>();
        builder.Services.AddScoped<CandidateReviewQueries>();
        builder.Services.AddScoped<ICandidateReviewReads, PostgresCandidateReviewReads>();
        builder.Services.AddScoped<SaveCandidateReview>();
        builder.Services.AddScoped<ICandidateReviewWriter, PostgresCandidateReviewWriter>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<ITranscriptReindex, PostgresTranscriptReindex>();
        builder.Services.AddScoped<PostgresSemanticIndex>();
        builder.Services.AddScoped<IIndexedDocumentReads>(sp => sp.GetRequiredService<PostgresSemanticIndex>());
        builder.Services.AddScoped<ISemanticSearchIndex>(sp => sp.GetRequiredService<PostgresSemanticIndex>());
        builder.Services.AddScoped<DocumentSearchService>();
        builder.Services.AddScoped<ReindexTranscriptHandler>();
        SpurEmbeddingSettings.Register(builder.Services, builder.Configuration, builder.Environment.IsEnvironment(SettingNames.TestingEnvironment));
        WorkspaceSecurity.Register(builder.Services);
    }

    /// <summary>Apply existing migrations before account provisioning or accepting requests.</summary>
    /// <param name="app">Built API with its root services, configuration and lifetime.</param>
    internal static async Task InitializeAsync(WebApplication app)
    {
        var rawDirect = app.Configuration["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(rawDirect))
            rawDirect = app.Configuration.GetConnectionString("Migrations");

        if (!string.IsNullOrWhiteSpace(rawDirect))
        {
            var migrationOptions = new DbContextOptionsBuilder<DocumentsDb>()
                .UseNpgsql(NormalizeConnectionString(rawDirect), npgsql => npgsql.UseVector())
                .Options;
            await using var migrationDb = new DocumentsDb(migrationOptions);
            await migrationDb.Database.MigrateAsync();
        }
        else
        {
            await using var migrateScope = app.Services.CreateAsyncScope();
            await migrateScope.ServiceProvider.GetRequiredService<DocumentsDb>().Database.MigrateAsync();
        }

        await using var scope = app.Services.CreateAsyncScope();
        await WorkspaceBootstrap.BootstrapAsync(scope.ServiceProvider, app.Configuration, app.Lifetime.ApplicationStopping);
    }

    private static string NormalizeConnectionString(string raw)
    {
        var trimmed = raw.Trim().Trim('"', '\'');
        string rest;
        if (trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            rest = trimmed["postgresql://".Length..];
        else if (trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
            rest = trimmed["postgres://".Length..];
        else
            return trimmed;

        var at = rest.LastIndexOf('@');
        if (at < 0)
            throw new InvalidOperationException("DATABASE_URL is missing '@' separating credentials from host.");

        var userInfo = rest[..at];
        var hostAndPath = rest[(at + 1)..];
        var colon = userInfo.IndexOf(':');
        var username = colon >= 0 ? userInfo[..colon] : userInfo;
        var password = colon >= 0 ? userInfo[(colon + 1)..] : "";

        var queryIdx = hostAndPath.IndexOf('?');
        var withoutQuery = queryIdx >= 0 ? hostAndPath[..queryIdx] : hostAndPath;
        var slash = withoutQuery.IndexOf('/');
        var hostPort = slash >= 0 ? withoutQuery[..slash] : withoutQuery;
        var database = slash >= 0 ? withoutQuery[(slash + 1)..] : "postgres";

        var port = 5432;
        var host = hostPort;
        var portColon = hostPort.LastIndexOf(':');
        if (portColon > 0 && int.TryParse(hostPort[(portColon + 1)..], out var parsedPort))
        {
            host = hostPort[..portColon];
            port = parsedPort;
        }

        var csb = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = string.IsNullOrWhiteSpace(database) ? "postgres" : database,
            Username = SafeUnescape(username),
            Password = SafeUnescape(password),
            SslMode = SslMode.Require,
            Timeout = 15,
            CommandTimeout = 30
        };

        if (csb.Port == 6543 || csb.Host.Contains("-pooler.", StringComparison.OrdinalIgnoreCase))
        {
            csb.MaxAutoPrepare = 0;
            csb.NoResetOnClose = true;
        }

        return csb.ConnectionString;
    }

    private static string SafeUnescape(string value)
    {
        try { return Uri.UnescapeDataString(value); }
        catch (UriFormatException) { return value; }
    }
}
