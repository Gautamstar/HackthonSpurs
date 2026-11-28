using HackthonSpurs.Api.Http;
using HackthonSpurs.Api.Storage;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using System.Security.Cryptography;

namespace HackthonSpurs.Api.Endpoints.Storage;

internal static class StorageEndpoints
{
    public sealed record SignedUrlRequest(int? ExpiresInSeconds);

    /// <summary>Map the administrative legacy bucket and authenticated receipt download without publishing originals.</summary>
    public static void Map(WebApplication app)
    {
        var storage = app.MapGroup(Wire.Storage).RequireAuthorization(Wire.AdminRole);
        storage.MapGet(Wire.StorageHealth, (S3StorageSettings s) => Results.Ok(new
        {
            configured = s.IsConfigured,
            region = s.Region,
            bucket = s.BucketName
        }));
        storage.MapGet(Wire.StorageObjects, ListObjects);
        storage.MapGet(Wire.StorageObject, DownloadObject);
        storage.MapPost(Wire.StorageSignedObject, CreateSignedUrl);
        storage.MapDelete(Wire.StorageObject, DeleteObject).RequireAuthorization(Wire.AdminRole);

        app.MapGet(Wire.Documents + Wire.ReceiptOriginal, DownloadDocumentOriginal);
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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiProblems.Unavailable();
        }
    }

    private static async Task<IResult> DownloadObject(string name, HttpRequest request, S3ObjectStorage storage, CancellationToken ct)
    {
        if (!IsSafeObjectName(name))
            return ApiProblems.Error(Errors.InvalidObjectName);
        if (!storage.IsConfigured)
            return ApiProblems.Error(Errors.LegacyStorageDisabled);

        try
        {
            var file = await storage.DownloadAsync(name, ct);
            if (file is null || file.Value.Bytes.Length == 0)
                return ApiProblems.Error(Errors.ObjectNotFound);

            return Results.File(file.Value.Bytes, Media.Binary, fileDownloadName: name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiProblems.Unavailable();
        }
    }

    private static async Task<IResult> CreateSignedUrl(string name, HttpRequest request, S3ObjectStorage storage, CancellationToken ct)
    {
        if (!IsSafeObjectName(name))
            return ApiProblems.Error(Errors.InvalidObjectName);
        if (!storage.IsConfigured)
            return ApiProblems.Error(Errors.LegacyStorageDisabled);

        var expires = 600;
        if (request.ContentLength is > 0)
        {
            try
            {
                var body = await request.ReadFromJsonAsync<SignedUrlRequest>(ct);
                if (body?.ExpiresInSeconds is > 0)
                    expires = body.ExpiresInSeconds.Value;
            }
            catch (System.Text.Json.JsonException) { return ApiProblems.Invalid(); }
        }

        try
        {
            var signedUrl = await storage.CreateSignedUrlAsync(name, expires);
            return Results.Ok(new { name, bucket = storage.BucketName, expiresInSeconds = Math.Clamp(expires, 30, 86400), signedUrl });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiProblems.Unavailable();
        }
    }

    private static async Task<IResult> DeleteObject(string name, S3ObjectStorage storage, CancellationToken ct)
    {
        if (!IsSafeObjectName(name))
            return ApiProblems.Error(Errors.InvalidObjectName);
        if (!storage.IsConfigured)
            return ApiProblems.Error(Errors.LegacyStorageDisabled);

        try
        {
            await storage.DeleteAsync(name, ct);
            return Results.NoContent();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiProblems.Unavailable();
        }
    }

    private static async Task<IResult> DownloadDocumentOriginal(
        string id,
        HttpRequest request,
        IOriginalMetadataReads metadata,
        IConfiguration config,
        S3ObjectStorage s3Storage,
        CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "D", out var documentId))
            return ApiProblems.InvalidId();

        if (config.GetValue<bool>(SettingNames.ObjectStoreEnabled)) return ApiProblems.NotFound();
        var doc = await metadata.FindAsync(documentId, ct);
        if (doc is null)
            return ApiProblems.NotFound();

        var fileName = $"{documentId:D}{ExtensionFor(doc.MediaType)}";
        var objectName = documentId.ToString("N") + Wire.OriginalSuffix;
        byte[]? bytes = null;

        if (doc.ByteCount < 1 || doc.ByteCount > Policy.MaxDocumentBytes) return ApiProblems.Unavailable();
        var localPath = s3Storage.LocalOriginalPath(documentId);
        if (File.Exists(localPath))
        {
            await using var stream = File.OpenRead(localPath);
            if (stream.Length != doc.ByteCount) return ApiProblems.Unavailable();
            bytes = new byte[(int)doc.ByteCount];
            await stream.ReadExactlyAsync(bytes, ct);
        }
        else if (s3Storage.IsConfigured)
            bytes = (await s3Storage.DownloadAsync(objectName, ct))?.Bytes;
        if (bytes is null) return ApiProblems.NotFound();
        if (bytes.LongLength != doc.ByteCount || Convert.ToHexStringLower(SHA256.HashData(bytes)) != doc.Sha256)
            return ApiProblems.Unavailable();
        return Results.File(bytes, doc.MediaType, fileDownloadName: fileName);
    }

    private static bool IsSafeObjectName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Length <= 256 &&
        !name.Contains(Wire.ParentPath) &&
        !name.Contains('/') &&
        !name.Contains('\\');

    private static string ExtensionFor(string mediaType) => mediaType switch
    {
        Media.Pdf => FileFormat.DownloadPdf,
        Media.Csv => FileFormat.DownloadCsv,
        Media.Workbook => FileFormat.DownloadWorkbook,
        Media.Word => FileFormat.DownloadWord,
        Media.Png => FileFormat.DownloadPng,
        Media.Jpeg => FileFormat.DownloadJpeg,
        _ => FileFormat.DownloadBinary
    };

}
