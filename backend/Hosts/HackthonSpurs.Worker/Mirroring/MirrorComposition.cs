using Amazon.Runtime;
using Amazon.S3;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Documents.Persistence.Processing;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Text.RegularExpressions;

namespace HackthonSpurs.Worker.Mirroring;

internal static class MirrorComposition
{
    /// <summary>Register the isolated mirror lane for builder; invalid or incomplete destinations fail closed.</summary>
    internal static void Register(HostApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var root = config[SettingNames.StorageRoot];
        var bucket = config[SettingNames.MirrorBucket];
        var region = config[SettingNames.MirrorRegion];
        var key = config[SettingNames.MirrorAccessKey];
        var secret = config[SettingNames.MirrorSecretKey];
        var token = config[SettingNames.MirrorSessionToken];
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)
            || string.IsNullOrWhiteSpace(bucket) || !Regex.IsMatch(bucket, Wire.MirrorBucketPattern)
            || string.IsNullOrWhiteSpace(region) || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(secret)
            || !Uri.TryCreate(config[SettingNames.MirrorEndpoint], UriKind.Absolute, out var endpoint)
            || endpoint.AbsolutePath != "/" || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0
            || (endpoint.Scheme != Uri.UriSchemeHttps && !(builder.Environment.IsEnvironment(SettingNames.TestingEnvironment)
                && endpoint.AbsoluteUri == ServiceDefaults.MirrorTestEndpoint)))
            throw new InvalidOperationException(ResourceText.MirrorInvalid);
        AWSCredentials credentials = string.IsNullOrEmpty(token)
            ? new BasicAWSCredentials(key, secret) : new SessionAWSCredentials(key, secret, token);
        builder.Services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(credentials, new AmazonS3Config
        {
            ServiceURL = endpoint.AbsoluteUri, AuthenticationRegion = region, ForcePathStyle = true, MaxErrorRetry = 0
        }));
        builder.Services.AddSingleton(new MirrorLocation(root, bucket));
        builder.Services.AddSingleton<IOriginalMirrorJobs, PostgresOriginalMirror>();
        builder.Services.AddSingleton<IOriginalMirrorWriter, PrivateOriginalWriter>();
        builder.Services.AddSingleton<ProcessOriginalMirror>();
        builder.Services.AddHostedService<OriginalMirrorWorker>();
    }
}
