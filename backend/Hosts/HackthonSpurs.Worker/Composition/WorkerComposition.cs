using Amazon.Runtime;
using Amazon.S3;
using Amazon.Runtime;
using Amazon.S3;
using HackthonSpurs.Application.Embeddings;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Documents.Embeddings;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Documents.Persistence.Processing;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Indexing;
using HackthonSpurs.Worker.Mirroring;
using HackthonSpurs.Worker.Ocr;
using HackthonSpurs.Worker.Ocr.Rendering;
using HackthonSpurs.Worker.Processing;
using HackthonSpurs.Worker.Workbooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace HackthonSpurs.Worker.Composition;

internal static class WorkerComposition
{
    /// <summary>Register shared persistence and exactly one document or index lane.</summary>
    /// <param name="builder">Worker builder supplying services, configuration and hosting settings.</param>
    /// <returns>True when the index lane was selected and needs a provider validation at startup.</returns>
    internal static bool Register(HostApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var rawConnection = config.GetConnectionString(SettingNames.DocumentConnection);
        if (string.IsNullOrWhiteSpace(rawConnection))
            rawConnection = config["DATABASE_URL_POOLED"];
        if (string.IsNullOrWhiteSpace(rawConnection))
            rawConnection = config["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(rawConnection))
            throw new InvalidOperationException(ResourceText.ConnectionRequired);
        var connection = NormalizeConnectionString(rawConnection);
        builder.Services.AddSingleton(_ =>
        {
            var dataSourceBuilder = new NpgsqlDataSourceBuilder(connection);
            dataSourceBuilder.UseVector();
            return dataSourceBuilder.Build();
        });

        if (config.GetValue<bool>(SettingNames.IndexWorker))
        {
            SpurEmbeddingSettings.Register(builder.Services, config, builder.Environment.IsEnvironment(SettingNames.TestingEnvironment));
            builder.Services.AddSingleton<IIndexJobs, PostgresIndexJobs>();
            builder.Services.AddSingleton<ProcessIndexJob>();
            builder.Services.AddHostedService<IndexWorker>();
            return true;
        }

        RegisterDocumentLane(builder.Services, config);
        return false;
    }

    /// <summary>Reject index startup when the selected lane has no configured embedding provider.</summary>
    /// <param name="host">Built worker with the lane's registered options.</param>
    /// <param name="indexLane">Whether the index lane was registered.</param>
    internal static void Validate(IHost host, bool indexLane)
    {
        if (indexLane && !host.Services.GetRequiredService<EmbeddingProfile>().IsConfigured)
            throw new InvalidOperationException(ResourceText.RequireIndexing);
    }

    /// <summary>Configure one document queue, its private reader and the corresponding processing limits.</summary>
    /// <param name="services">Host registrations for the document lane.</param>
    /// <param name="config">Settings for originals, the private reader and OCR budgets.</param>
    private static void RegisterDocumentLane(IServiceCollection services, IConfiguration config)
    {
        var root = config[SettingNames.StorageRoot] ?? "";
        if (!Path.IsPathFullyQualified(root)) throw new InvalidOperationException(ResourceText.RequireRoot);
        OriginalObjectStore.Register(services, config);
        services.AddSingleton(sp => new VerifiedOriginal(root, sp.GetService<OriginalObjectStore>()));
        services.AddSingleton<ProcessReadingJob>();
        services.AddHostedService<DocumentWorker>();
        if (config.GetValue<bool>(SettingNames.WorkbookWorker))
        {
            services.AddSingleton<IReadingJobs>(sp =>
                new PostgresReadingJobs(sp.GetRequiredService<NpgsqlDataSource>(), ReadingLane.Workbook, string.Empty));
            services.AddSingleton<IDocumentReader, NativeWorkbookReader>();
            return;
        }

        // Restrict each worker to its private reader and disjoint queue filter.
        var endpoint = new Uri(config[SettingNames.ReaderEndpoint] ?? throw new InvalidOperationException(ResourceText.RequireReader));
        bool spur = endpoint == new Uri(ServiceDefaults.SpurReader) || endpoint == new Uri(ServiceDefaults.RailwaySpurReader);
        if (!spur && endpoint != new Uri(ServiceDefaults.FixtureReader))
            throw new InvalidOperationException(ResourceText.UnsupportedReader);
        services.AddSingleton<IReadingJobs>(sp =>
            new PostgresReadingJobs(sp.GetRequiredService<NpgsqlDataSource>(), spur ? ReadingLane.Spur : ReadingLane.Fixture, FixtureLane.Hash));
        services.AddSingleton(_ => new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false
        })
        { Timeout = TimeSpan.FromSeconds(Policy.ReaderSeconds), MaxResponseContentBufferSize = spur ? Policy.MaxPageReply : Policy.MaxFixtureReply });
        var target = spur ? OcrBudgets.ImageTarget(config[SettingNames.OcrImageTarget]) : Policy.MaxFixtureBytes;
        var bands = new BandPlanner(target, OcrBudgets.JsonLimit(config[SettingNames.OcrJsonLimit]),
            config[SettingNames.VisionModelEnv] ?? (spur ? throw new InvalidOperationException(ResourceText.InvalidVisionModel) : string.Empty),
            config.GetValue(SettingNames.OcrAdaptiveMonochrome, true));
        var s3Endpoint = config["AWS_ENDPOINT_URL_S3"]?.Trim().Trim('"', '\'');
        var s3Key = config["AWS_ACCESS_KEY_ID"]?.Trim().Trim('"', '\'');
        var s3Secret = config["AWS_SECRET_ACCESS_KEY"]?.Trim().Trim('"', '\'');
        var s3Region = config["AWS_REGION"]?.Trim().Trim('"', '\'');
        var s3Bucket = config["S3_BUCKET"]?.Trim().Trim('"', '\'');
        IAmazonS3? s3Client = null;
        if (!string.IsNullOrWhiteSpace(s3Endpoint) && !string.IsNullOrWhiteSpace(s3Key) &&
            !string.IsNullOrWhiteSpace(s3Secret) && !string.IsNullOrWhiteSpace(s3Bucket))
        {
            s3Client = new AmazonS3Client(new BasicAWSCredentials(s3Key, s3Secret), new AmazonS3Config
            {
                ServiceURL = s3Endpoint,
                AuthenticationRegion = string.IsNullOrWhiteSpace(s3Region) ? "us-east-2" : s3Region,
                ForcePathStyle = true
            });
            services.AddSingleton(s3Client);
        }

        services.AddSingleton<IDocumentReader>(sp => new ReaderClient(sp.GetRequiredService<HttpClient>(), endpoint, root, bands, s3Client, s3Bucket));
        services.AddSingleton<ProcessReadingJob>();
        services.AddHostedService<DocumentWorker>();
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
