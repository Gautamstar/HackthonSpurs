using Amazon.Runtime;
using HackthonSpurs.Resources;
using Amazon.S3;
using Amazon.S3.Model;
using HackthonSpurs.Documents.Storage;

namespace HackthonSpurs.Api.Storage;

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
    private readonly StorageSettings _localSettings;
    private readonly S3StorageSettings _settings;
    private readonly ILogger<S3ObjectStorage> _logger;

    public S3ObjectStorage(StorageSettings localSettings, S3StorageSettings settings, ILogger<S3ObjectStorage> logger)
    {
        _localSettings = localSettings;
        _settings = settings;
        _logger = logger;

        if (settings.IsConfigured)
        {
            if (!Uri.TryCreate(settings.EndpointUrl.Trim(), UriKind.Absolute, out var endpoint)
                || endpoint.Scheme != Uri.UriSchemeHttps || endpoint.UserInfo.Length != 0
                || endpoint.AbsolutePath != "/" || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0)
                throw new InvalidOperationException(ResourceText.MirrorInvalid);
            var config = new AmazonS3Config
            {
                ServiceURL = endpoint.AbsoluteUri,
                AuthenticationRegion = string.IsNullOrWhiteSpace(settings.Region) ? ServiceDefaults.LegacyRegion : settings.Region.Trim().Trim('"', '\''),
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
    public string LocalOriginalPath(Guid documentId) => Path.Combine(_localSettings.Root, documentId.ToString("N") + Wire.OriginalSuffix);

    public async Task TryUploadOriginalAsync(Guid documentId, string? contentType, CancellationToken ct)
    {
        if (_client is null)
            return;

        var path = LocalOriginalPath(documentId);
        if (!File.Exists(path))
            return;

        try
        {
            var key = documentId.ToString("N") + Wire.OriginalSuffix;
            await using var stream = File.OpenRead(path);
            await _client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _settings.BucketName,
                Key = key,
                InputStream = stream,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? Media.Binary : contentType,
                DisablePayloadSigning = true
            }, ct);

            _logger.LogInformation(ResourceText.LegacyMirrorSuccess, documentId, _settings.BucketName, key);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning( ResourceText.LegacyMirrorFailed, documentId, _settings.BucketName);
        }
    }

    public async Task<IReadOnlyList<BucketObjectSummary>> ListAsync(CancellationToken ct)
    {
        if (_client is null)
            throw new InvalidOperationException(ResourceText.LegacyStorageNotConfigured);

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

            if (response.ContentLength < 0 || response.ContentLength > Policy.MaxDocumentBytes)
                throw new IOException(ResourceText.OriginalIncomplete);
            var bytes = new byte[(int)response.ContentLength];
            await response.ResponseStream.ReadExactlyAsync(bytes, ct);
            return (bytes, response.Headers.ContentType ?? Media.Binary);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task<string> CreateSignedUrlAsync(string key, int expiresInSeconds)
    {
        if (_client is null)
            throw new InvalidOperationException(ResourceText.LegacyStorageNotConfigured);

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
            throw new InvalidOperationException(ResourceText.LegacyStorageNotConfigured);

        await _client.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = _settings.BucketName,
            Key = key
        }, ct);
    }

    public void Dispose() => _client?.Dispose();
}
