using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Text.RegularExpressions;

namespace HackthonSpurs.Documents.Storage;

/// <summary>Store verified originals at opaque keys in the configured private bucket; never list, link or delete.</summary>
public sealed class OriginalObjectStore(IAmazonS3 client, string bucket)
{
    /// <summary>Enable the object adapter only for explicit configuration; leave existing local storage unchanged.</summary>
    public static void Register(IServiceCollection services, IConfiguration config)
    {
        if (!config.GetValue<bool>(SettingNames.ObjectStoreEnabled)) return;
        var bucket = config[SettingNames.ObjectBucket];
        var key = config[SettingNames.ObjectKey];
        var secret = config[SettingNames.ObjectSecret];
        var region = config[SettingNames.ObjectRegion];
        if (config.GetValue<bool>(SettingNames.MirrorEnqueue) || string.IsNullOrWhiteSpace(bucket)
            || !Regex.IsMatch(bucket, Wire.MirrorBucketPattern) || string.IsNullOrWhiteSpace(key)
            || string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(region)
            || !Uri.TryCreate(config[SettingNames.ObjectEndpoint], UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps || endpoint.AbsolutePath != "/" || endpoint.UserInfo.Length != 0
            || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0)
            throw new InvalidOperationException(ResourceText.MirrorInvalid);
        services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(new BasicAWSCredentials(key, secret), new AmazonS3Config
        {
            ServiceURL = endpoint.AbsoluteUri, AuthenticationRegion = region, ForcePathStyle = true,
            MaxErrorRetry = 0, Timeout = TimeSpan.FromSeconds(Policy.MirrorTimeoutSeconds)
        }));
        services.AddSingleton(sp => new OriginalObjectStore(sp.GetRequiredService<IAmazonS3>(), bucket));
    }

    /// <summary>Publish the validated file at path for id with its expected SHA-256, honoring ct before the job commits.</summary>
    public async Task WriteAsync(Guid id, string path, string sha256, CancellationToken ct)
    {
        await using var input = File.OpenRead(path);
        try
        {
            await client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = bucket, Key = Key(id), InputStream = input, AutoCloseStream = false,
                UseChunkEncoding = false, ChecksumSHA256 = Convert.ToBase64String(Convert.FromHexString(sha256))
            }, ct);
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        { throw new IOException(ResourceText.OriginalIncomplete); }
    }

    /// <summary>Read exactly the bounded destination length for id; caller verifies the digest before OCR. ct cancels I/O.</summary>
    public async Task<bool> ReadAsync(Guid id, byte[] destination, CancellationToken ct)
    {
        try
        {
            using var response = await client.GetObjectAsync(bucket, Key(id), ct);
            if (response.ContentLength != destination.LongLength) return false;
            await response.ResponseStream.ReadExactlyAsync(destination, ct);
            return true;
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        { throw new IOException(ResourceText.OriginalIncomplete); }
    }

    /// <summary>Derive the object key from the server-generated document id only.</summary>
    private static string Key(Guid id) => Wire.MirrorPrefix + id.ToString("N") + Wire.OriginalSuffix;
}
