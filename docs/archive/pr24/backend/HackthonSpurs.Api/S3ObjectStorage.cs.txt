using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using HackthonSpurs.Documents.Storage;

namespace HackthonSpurs.Api;

internal sealed record S3StorageSettings(
    string EndpointUrl,
    string AccessKeyId,
    string SecretAccessKey,
    string Region,
    string BucketName)
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(EndpointUrl) &&
        !string.IsNullOrWhiteSpace(AccessKeyId) &&
        !string.IsNullOrWhiteSpace(SecretAccessKey) &&
        !string.IsNullOrWhiteSpace(BucketName);
}

internal sealed record BucketObjectSummary(
    string Name,
    string? Id,
    long? Size,
    string? MimeType,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? CreatedAt);

internal sealed class S3ObjectStorage : IDisposable
{
    private readonly AmazonS3Client? _client;
    private readonly OriginalStore _localStore;
    private readonly S3StorageSettings _settings;
    private readonly ILogger<S3ObjectStorage> _logger;

    public S3ObjectStorage(OriginalStore localStore, S3StorageSettings settings, ILogger<S3ObjectStorage> logger)
    {
        _localStore = localStore;
        _settings = settings;
        _logger = logger;

        if (settings.IsConfigured)
        {
            var config = new AmazonS3Config
            {
                ServiceURL = settings.EndpointUrl.Trim().Trim('"', '\''),
                AuthenticationRegion = string.IsNullOrWhiteSpace(settings.Region) ? "us-east-2" : settings.Region.Trim().Trim('"', '\''),
                ForcePathStyle = true
            };
            var creds = new BasicAWSCredentials(
                settings.AccessKeyId.Trim().Trim('"', '\''),
                settings.SecretAccessKey.Trim().Trim('"', '\''));
            _client = new AmazonS3Client(creds, config);
        }
    }

    public bool IsConfigured => _client is not null;
    public string BucketName => _settings.BucketName;
    public string EndpointUrl => _settings.EndpointUrl;

    public async Task TryUploadOriginalAsync(Guid documentId, string? contentType, CancellationToken ct)
    {
        if (_client is null)
            return;

        var path = _localStore.GetOriginalPath(documentId);
        if (!File.Exists(path))
            return;

        try
        {
            var key = $"{documentId:N}.original";
            await using var stream = File.OpenRead(path);
            var req = new PutObjectRequest
            {
                BucketName = _settings.BucketName,
                Key = key,
                InputStream = stream,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                DisablePayloadSigning = true
            };
            await _client.PutObjectAsync(req, ct);

            _logger.LogInformation(
                "Mirrored document {DocumentId} to S3 bucket '{Bucket}' as {Key}.",
                documentId,
                _settings.BucketName,
                key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Could not mirror document {DocumentId} to S3 bucket '{Bucket}'.",
                documentId,
                _settings.BucketName);
        }
    }

    public async Task<IReadOnlyList<BucketObjectSummary>> ListAsync(CancellationToken ct)
    {
        if (_client is null)
            throw new InvalidOperationException("S3 object storage is not configured.");

        var response = await _client.ListObjectsV2Async(new ListObjectsV2Request
        {
            BucketName = _settings.BucketName,
            MaxKeys = 200
        }, ct);

        return (response.S3Objects ?? [])
            .OrderByDescending(o => o.LastModified)
            .Select(o => new BucketObjectSummary(
                o.Key,
                o.ETag?.Trim('"'),
                o.Size,
                null,
                o.LastModified,
                o.LastModified))
            .ToList();
    }

    public async Task<(byte[] Bytes, string ContentType)?> DownloadAsync(string key, CancellationToken ct)
    {
        if (_client is null)
            return null;

        try
        {
            using var response = await _client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _settings.BucketName,
                Key = key
            }, ct);

            await using var ms = new MemoryStream();
            await response.ResponseStream.CopyToAsync(ms, ct);
            return (ms.ToArray(), response.Headers.ContentType ?? "application/octet-stream");
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task<string> CreateSignedUrlAsync(string key, int expiresInSeconds)
    {
        if (_client is null)
            throw new InvalidOperationException("S3 object storage is not configured.");

        var clamped = Math.Clamp(expiresInSeconds, 30, 86400);
        var url = _client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _settings.BucketName,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.AddSeconds(clamped)
        });
        return Task.FromResult(url);
    }

    public async Task DeleteAsync(string key, CancellationToken ct)
    {
        if (_client is null)
            throw new InvalidOperationException("S3 object storage is not configured.");

        await _client.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = _settings.BucketName,
            Key = key
        }, ct);
    }

    public void Dispose() => _client?.Dispose();
}
