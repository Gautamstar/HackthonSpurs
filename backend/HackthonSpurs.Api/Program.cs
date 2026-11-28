using HackthonSpurs.Api;
using HackthonSpurs.Documents.Embeddings;
using HackthonSpurs.Documents.Persistence;
using HackthonSpurs.Documents.Storage;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var rawDirect = builder.Configuration["DATABASE_URL"];
if (string.IsNullOrWhiteSpace(rawDirect))
    rawDirect = builder.Configuration.GetConnectionString("Migrations");
var rawPooled = builder.Configuration["DATABASE_URL_POOLED"];
if (string.IsNullOrWhiteSpace(rawPooled))
    rawPooled = builder.Configuration.GetConnectionString("Documents");

var rawRuntime = !string.IsNullOrWhiteSpace(rawPooled) ? rawPooled : rawDirect;
var rawMigration = !string.IsNullOrWhiteSpace(rawDirect) ? rawDirect : rawPooled;
if (string.IsNullOrWhiteSpace(rawRuntime))
    throw new InvalidOperationException("DATABASE_URL or DATABASE_URL_POOLED is required.");

var runtimeConnection = NormalizeConnectionString(rawRuntime);
var migrationConnection = NormalizeConnectionString(rawMigration!);
var maxBytes = builder.Configuration.GetValue<long>("Storage:MaxFileBytes");
var root = builder.Configuration["Storage:Root"];
if (maxBytes is <= 0 or > 1024L * 1024 * 1024 || string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
    throw new InvalidOperationException("Provide an absolute Storage:Root and a valid Storage:MaxFileBytes (1 byte to 1 GiB).");

var spurBaseUrl = builder.Configuration["Spur:BaseUrl"] ?? "https://ai.spuric.com/v1";
var spurSettings = new SpurEmbeddingSettings(
    spurBaseUrl,
    builder.Configuration["Spur:ApiKey"] ?? "",
    builder.Configuration["Spur:EmbedModel"] ?? "bge-m3");
var visionBaseUrl = builder.Configuration["Spur:VisionBaseUrl"];
var resolvedVisionBaseUrl = string.IsNullOrWhiteSpace(visionBaseUrl) ? spurBaseUrl : visionBaseUrl;
var visionApiKey = builder.Configuration["Spur:VisionApiKey"] ?? "";
var visionModel = builder.Configuration["Spur:VisionModel"] ?? "";
var visionSettings = new SpurVisionSettings(resolvedVisionBaseUrl, visionApiKey, visionModel);

var chatBaseUrl = builder.Configuration["Spur:ChatBaseUrl"];
var chatApiKey = builder.Configuration["Spur:ChatApiKey"];
var chatModel = builder.Configuration["Spur:ChatModel"];
var chatSettings = new SpurChatSettings(
    string.IsNullOrWhiteSpace(chatBaseUrl) ? resolvedVisionBaseUrl : chatBaseUrl,
    string.IsNullOrWhiteSpace(chatApiKey) ? (string.IsNullOrWhiteSpace(visionApiKey) ? spurSettings.ApiKey : visionApiKey) : chatApiKey,
    string.IsNullOrWhiteSpace(chatModel) ? visionModel : chatModel);

var s3Settings = new S3StorageSettings(
    builder.Configuration["AWS_ENDPOINT_URL_S3"] ?? "",
    builder.Configuration["AWS_ACCESS_KEY_ID"] ?? "",
    builder.Configuration["AWS_SECRET_ACCESS_KEY"] ?? "",
    builder.Configuration["AWS_REGION"] ?? "us-east-2",
    builder.Configuration["S3_BUCKET"] ?? "originals");

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxBytes + 65536); // includes multipart framing
builder.Services.AddDbContext<DocumentsDb>(options => options.UseNpgsql(runtimeConnection, o => o.UseVector()));
builder.Services.AddSingleton(new StorageSettings(root, maxBytes));
builder.Services.AddSingleton(spurSettings);
builder.Services.AddSingleton(visionSettings);
builder.Services.AddSingleton(chatSettings);
builder.Services.AddSingleton(s3Settings);
builder.Services.AddSingleton<OriginalStore>();
builder.Services.AddSingleton<S3ObjectStorage>();
builder.Services.AddSingleton<EmbeddingWorkQueue>();
builder.Services.AddScoped<Ingestion>();
builder.Services.AddHttpClient<SpurEmbeddingClient>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient<SpurVisionOcrClient>(client => client.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddHttpClient<SpurHsCodeClient>(client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<DocumentSearchService>();
builder.Services.AddHostedService<DocumentEmbeddingWorker>();

var app = builder.Build();
var migrationOptions = new DbContextOptionsBuilder<DocumentsDb>()
    .UseNpgsql(migrationConnection, o => o.UseVector())
    .Options;
await using (var migrationDb = new DocumentsDb(migrationOptions))
    await migrationDb.Database.MigrateAsync();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    try { await next(context); }
    catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested &&
        IsPersistenceOrStorageFailure(ex))
    {
        app.Logger.LogWarning("Document service unavailable. Trace: {TraceId}", context.TraceIdentifier);
        await ApiProblems.Unavailable().ExecuteAsync(context);
    }
});

var documents = app.MapGroup("/api/documents");
documents.MapPost("", UploadEndpoint.Handle);
documents.MapGet("/{id}", DocumentQueries.Status);
documents.MapGet("/{id}/result", DocumentQueries.Result);
documents.MapPost("/{id}/index", SearchEndpoints.Index);
documents.MapGet("/{id}/chunks", SearchEndpoints.Chunks);
documents.MapGet("/{id}/original", StorageEndpoints.DownloadDocumentOriginal);

var storage = app.MapGroup("/api/storage");
storage.MapGet("/objects", StorageEndpoints.ListObjects);
storage.MapGet("/objects/{name}", StorageEndpoints.DownloadObject);
storage.MapPost("/objects/{name}/signed-url", StorageEndpoints.CreateSignedUrl);
storage.MapDelete("/objects/{name}", StorageEndpoints.DeleteObject);

var search = app.MapGroup("/api/search");
search.MapPost("", SearchEndpoints.Search);
search.MapGet("/stats", SearchEndpoints.Stats);

app.MapPost("/api/hs-codes/suggest", SearchEndpoints.SuggestHsCodes);
app.MapGet("/api/storage/health", (S3StorageSettings s) => Results.Ok(new
{
    configured = s.IsConfigured,
    endpoint = s.IsConfigured ? s.EndpointUrl : null,
    region = s.Region,
    bucket = s.BucketName
}));

await app.RunAsync();

static bool IsPersistenceOrStorageFailure(Exception error)
{
    // EF's execution strategy can wrap transient provider exceptions in InvalidOperationException.
    // An outage is a retryable HTTP failure, not a terminal document-processing failure.
    for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        if (cause is NpgsqlException or DbUpdateException or IOException or UnauthorizedAccessException or TimeoutException)
            return true;
    return false;
}

static string NormalizeConnectionString(string raw)
{
    var trimmed = raw.Trim().Trim('"', '\'');
    string rest;
    if (trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        rest = trimmed["postgresql://".Length..];
    else if (trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
        rest = trimmed["postgres://".Length..];
    else
        return trimmed;

    // Split on the LAST '@' so unescaped '@' characters inside passwords still parse cleanly.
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

    // PgBouncer transaction poolers (Neon "-pooler." or Supabase port 6543) require disabling prepared statements.
    if (csb.Port == 6543 || csb.Host.Contains("-pooler.", StringComparison.OrdinalIgnoreCase))
    {
        csb.MaxAutoPrepare = 0;
        csb.NoResetOnClose = true;
    }

    return csb.ConnectionString;
}

static string SafeUnescape(string value)
{
    try { return Uri.UnescapeDataString(value); }
    catch (UriFormatException) { return value; }
}
