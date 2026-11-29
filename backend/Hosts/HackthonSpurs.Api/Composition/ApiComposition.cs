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

namespace HackthonSpurs.Api.Composition;

internal static class ApiComposition
{
    /// <summary>Register document use cases, storage, persistence and workspace authentication.</summary>
    /// <param name="builder">API builder supplying services, configuration and hosting settings.</param>
    internal static void Register(WebApplicationBuilder builder)
    {
        var connection = DocumentConnections.Runtime(builder.Configuration);
        var maxBytes = string.IsNullOrEmpty(builder.Configuration[SettingNames.MaxFileBytes])
            ? Policy.MaxDocumentBytes : builder.Configuration.GetValue<long>(SettingNames.MaxFileBytes);
        var root = builder.Configuration[SettingNames.StorageRoot];
        if (maxBytes is <= 0 or > Policy.MaxStorageBytes || string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new InvalidOperationException(ResourceText.StorageInvalid);

        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxBytes + Policy.MultipartOverhead); // includes multipart framing
        builder.Services.AddDbContext<DocumentsDb>(options => options.UseNpgsql(connection, npgsql => npgsql.UseVector()));
        var s3Settings = new S3StorageSettings(
            builder.Configuration[SettingNames.LegacyEndpoint] ?? "",
            builder.Configuration[SettingNames.LegacyAccess] ?? "",
            builder.Configuration[SettingNames.LegacySecret] ?? "",
            builder.Configuration[SettingNames.LegacyRegion] ?? ServiceDefaults.LegacyRegion,
            builder.Configuration[SettingNames.LegacyBucket] ?? ServiceDefaults.LegacyBucket);

        builder.Services.AddSingleton(new StorageSettings(root, maxBytes));
        OriginalObjectStore.Register(builder.Services, builder.Configuration);
        if (s3Settings.IsConfigured && (builder.Configuration.GetValue<bool>(SettingNames.ObjectStoreEnabled)
            || builder.Configuration.GetValue<bool>(SettingNames.MirrorEnqueue)))
            throw new InvalidOperationException(ResourceText.MirrorInvalid);
        builder.Services.AddSingleton(s3Settings);
        builder.Services.AddSingleton<S3ObjectStorage>();
        builder.Services.AddSingleton<IOriginalStaging, OriginalStore>();
        builder.Services.AddScoped<AcceptDocumentHandler>();
        var enqueueMirror = builder.Configuration.GetValue<bool>(SettingNames.MirrorEnqueue);
        builder.Services.AddScoped<IDocumentAdmissions>(sp =>
            new PostgresDocumentAdmissions(sp.GetRequiredService<DocumentsDb>(), enqueueMirror));
        builder.Services.AddScoped<IOriginalMetadataReads, PostgresOriginalMetadataReads>();
        builder.Services.AddScoped<IDocumentObservationReads, PostgresDocumentObservationReads>();
        builder.Services.AddScoped<IDocumentReads, PostgresDocumentReads>();
        builder.Services.AddScoped<IDocumentInventoryReads, PostgresDocumentInventoryReads>();
        builder.Services.AddScoped<IEvidenceDirectoryReads, PostgresEvidenceDirectoryReads>();
        builder.Services.AddScoped<IWorkspaceAutomationReads, PostgresWorkspaceAutomationReads>();
        builder.Services.AddScoped<WorkspaceAutomationQueries>();
        builder.Services.AddScoped<ExtractEvidenceCandidates>();
        builder.Services.AddScoped<ReviewSources>();
        builder.Services.AddScoped<CandidateReviewQueries>();
        builder.Services.AddScoped<ICandidateReviewReads, PostgresCandidateReviewReads>();
        builder.Services.AddScoped<SaveCandidateReview>();
        builder.Services.AddScoped<ICandidateReviewWriter, PostgresCandidateReviewWriter>();
        builder.Services.AddScoped<IProductLineReads, PostgresProductLineReads>();
        builder.Services.AddScoped<IProductLineWriter, PostgresProductLineWriter>();
        builder.Services.AddScoped<ProductReviewRows>();
        builder.Services.AddScoped<ProductLineQueries>();
        builder.Services.AddScoped<IApplicabilityReads, ApplicabilityPostgresReads>();
        builder.Services.AddScoped<ApplicabilityQueries>();
        builder.Services.AddScoped<ApplicabilityRecordedQueries>();
        builder.Services.AddSingleton(new ProofCaseSettings(
            builder.Configuration.GetValue<bool>(SettingNames.ScopedProofWritesEnabled)));
        builder.Services.AddScoped<IProofCaseAvailability, PostgresProofCaseAvailability>();
        builder.Services.AddScoped<IProofCaseWriter, PostgresProofCaseWriter>();
        builder.Services.AddScoped<ProofCaseQueries>();
        builder.Services.AddScoped<ProofCaseEstablishment>();
        builder.Services.AddScoped<ProofCaseSourceActions>();
        builder.Services.AddScoped<ProofCaseReliance>();
        builder.Services.AddScoped<SaveProofCaseAction>();
        builder.Services.AddScoped<NativeBomProjection>();
        builder.Services.AddScoped<ITrackerObservationReads, PostgresTrackerObservationReads>();
        builder.Services.AddScoped<PrivateValueTrackerQueries>();
        builder.Services.AddScoped<CreateProductLine>();
        builder.Services.AddScoped<LinkProductSource>();
        builder.Services.AddScoped<SaveProductReliance>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<ITranscriptReindex, PostgresTranscriptReindex>();
        builder.Services.AddScoped<PostgresSemanticIndex>();
        builder.Services.AddScoped<IIndexedDocumentReads>(sp => sp.GetRequiredService<PostgresSemanticIndex>());
        builder.Services.AddScoped<ISemanticSearchIndex>(sp => sp.GetRequiredService<PostgresSemanticIndex>());
        builder.Services.AddScoped<DocumentSearchService>();
        builder.Services.AddScoped<ReindexTranscriptHandler>();
        SpurEmbeddingSettings.Register(builder.Services, builder.Configuration, builder.Environment.IsEnvironment(SettingNames.TestingEnvironment));
        HsChatComposition.Register(builder);
        AuditChatComposition.Register(builder);
        WorkspaceSecurity.Register(builder.Services);
        WorkContinuationComposition.Register(builder.Services);
    }

    /// <summary>Apply existing migrations before account provisioning or accepting requests.</summary>
    /// <param name="app">Built API with its root services, configuration and lifetime.</param>
    internal static async Task InitializeAsync(WebApplication app)
    {
        var rawDirect = app.Configuration[SettingNames.DbUrl];
        if (string.IsNullOrWhiteSpace(rawDirect))
            rawDirect = app.Configuration.GetConnectionString(SettingNames.DbMigrations);

        if (!string.IsNullOrWhiteSpace(rawDirect))
        {
            var migrationOptions = new DbContextOptionsBuilder<DocumentsDb>()
                .UseNpgsql(DocumentConnections.Normalize(rawDirect), npgsql => npgsql.UseVector())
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

}
