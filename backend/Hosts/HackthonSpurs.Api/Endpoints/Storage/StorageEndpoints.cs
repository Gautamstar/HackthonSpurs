using HackthonSpurs.Api.Http;
using HackthonSpurs.Api.Storage;
using HackthonSpurs.Documents.Persistence;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Api.Endpoints.Storage;

internal static class StorageEndpoints
{
    public sealed record SignedUrlRequest(int? ExpiresInSeconds);

    public static void Map(WebApplication app)
    {
        var storage = app.MapGroup("/api/storage");
        storage.MapGet("/health", (S3StorageSettings s) => Results.Ok(new
        {
            configured = s.IsConfigured,
            endpoint = s.IsConfigured ? s.EndpointUrl : null,
            region = s.Region,
            bucket = s.BucketName
        }));
        storage.MapGet("/objects", ListObjects);
        storage.MapGet("/objects/{name}", DownloadObject);
        storage.MapPost("/objects/{name}/signed-url", CreateSignedUrl);
        storage.MapDelete("/objects/{name}", DeleteObject).RequireAuthorization(Wire.AdminRole);

        app.MapGet($"{Wire.Documents}/{{id}}/original", DownloadDocumentOriginal);
    }

    private static async Task<IResult> ListObjects(S3ObjectStorage storage, CancellationToken ct)
    {
        if (!storage.IsConfigured)
            return Results.Ok(new { configured = false, bucket = storage.BucketName, objects = Array.Empty<BucketObjectSummary>() });

        try
        {
            var objects = await storage.ListAsync(ct);
            return Results.Ok(new { configured = true, bucket = storage.BucketName, objects });
        }
        catch (Exception ex)
        {
            return Problem(502, "storage_list_failed", $"Could not list S3 bucket '{storage.BucketName}': {ex.Message}");
        }
    }

    private static async Task<IResult> DownloadObject(string name, HttpRequest request, S3ObjectStorage storage, CancellationToken ct)
    {
        if (!IsSafeObjectName(name))
            return Problem(400, "invalid_object_name", "Invalid object name.");
        if (!storage.IsConfigured)
            return Problem(503, "storage_not_configured", "S3 object storage is not configured.");

        try
        {
            var file = await storage.DownloadAsync(name, ct);
            if (file is null || file.Value.Bytes.Length == 0)
                return Problem(404, "object_not_found", "Storage object not found.");

            var asAttachment = request.Query.ContainsKey("download");
            return asAttachment
                ? Results.File(file.Value.Bytes, file.Value.ContentType, fileDownloadName: name)
                : Results.File(file.Value.Bytes, file.Value.ContentType);
        }
        catch (Exception ex)
        {
            return Problem(502, "storage_download_failed", $"Could not download '{name}': {ex.Message}");
        }
    }

    private static async Task<IResult> CreateSignedUrl(string name, HttpRequest request, S3ObjectStorage storage, CancellationToken ct)
    {
        if (!IsSafeObjectName(name))
            return Problem(400, "invalid_object_name", "Invalid object name.");
        if (!storage.IsConfigured)
            return Problem(503, "storage_not_configured", "S3 object storage is not configured.");

        var expires = 600;
        if (request.ContentLength is > 0)
        {
            try
            {
                var body = await request.ReadFromJsonAsync<SignedUrlRequest>(ct);
                if (body?.ExpiresInSeconds is > 0)
                    expires = body.ExpiresInSeconds.Value;
            }
            catch { }
        }

        try
        {
            var signedUrl = await storage.CreateSignedUrlAsync(name, expires);
            return Results.Ok(new { name, bucket = storage.BucketName, expiresInSeconds = Math.Clamp(expires, 30, 86400), signedUrl });
        }
        catch (Exception ex)
        {
            return Problem(502, "storage_signed_url_failed", $"Could not sign URL for '{name}': {ex.Message}");
        }
    }

    private static async Task<IResult> DeleteObject(string name, S3ObjectStorage storage, CancellationToken ct)
    {
        if (!IsSafeObjectName(name))
            return Problem(400, "invalid_object_name", "Invalid object name.");
        if (!storage.IsConfigured)
            return Problem(503, "storage_not_configured", "S3 object storage is not configured.");

        try
        {
            await storage.DeleteAsync(name, ct);
            return Results.NoContent();
        }
        catch (Exception ex)
        {
            return Problem(502, "storage_delete_failed", $"Could not delete '{name}': {ex.Message}");
        }
    }

    private static async Task<IResult> DownloadDocumentOriginal(
        string id,
        HttpRequest request,
        DocumentsDb db,
        S3ObjectStorage s3Storage,
        CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var documentId))
            return ApiProblems.InvalidId();

        var doc = await db.Documents.AsNoTracking().SingleOrDefaultAsync(d => d.Id == documentId, ct);
        if (doc is null)
            return ApiProblems.NotFound();

        var fileName = $"{documentId:D}{ExtensionFor(doc.MediaType)}";
        var objectName = $"{documentId:N}.original";
        byte[]? bytes = null;

        if (s3Storage.IsConfigured)
        {
            try
            {
                var remote = await s3Storage.DownloadAsync(objectName, ct);
                bytes = remote?.Bytes;
            }
            catch { bytes = null; }
        }

        if (bytes is null || bytes.Length == 0)
        {
            var localPath = s3Storage.LocalOriginalPath(documentId);
            if (File.Exists(localPath))
                bytes = await File.ReadAllBytesAsync(localPath, ct);
        }

        if (bytes is null || bytes.Length == 0)
            return Problem(404, "original_not_found", "Original file is not available in S3 bucket or local store.");

        var asAttachment = request.Query.ContainsKey("download");
        return asAttachment
            ? Results.File(bytes, doc.MediaType, fileDownloadName: fileName)
            : Results.File(bytes, doc.MediaType);
    }

    private static bool IsSafeObjectName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Length <= 256 &&
        !name.Contains("..") &&
        !name.Contains('/') &&
        !name.Contains('\\');

    private static string ExtensionFor(string mediaType) => mediaType switch
    {
        "application/pdf" => ".pdf",
        "text/csv" => ".csv",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => ".xlsx",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ".docx",
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        _ => ".bin"
    };

    private static IResult Problem(int status, string code, string title) =>
        Results.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}
