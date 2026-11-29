using HackthonSpurs.Api.Auth;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Documents;

internal static class DocumentEndpoints
{
    /// <summary>Map document commands and read-only receipt operations with their existing access rules.</summary>
    /// <param name="app">Workspace API endpoint builder.</param>
    public static void Map(WebApplication app)
    {
        var documents = app.MapGroup(Wire.Documents);
        documents.MapGet("", DocumentInventoryEndpoint.Handle).RequireAuthorization();
        documents.MapPost("", UploadEndpoint.Handle).RequireAuthorization(Wire.JudgeWritePolicy)
            .WithMetadata(new JudgeWrite()).RequireRateLimiting(Wire.JudgeUploadLimit);
        documents.MapGet(Wire.ById, DocumentReadEndpoints.Status);
        documents.MapGet(Wire.Result, DocumentReadEndpoints.Result);
        documents.MapGet(ObservationDetail.Route, DocumentObservationEndpoint.Handle).RequireAuthorization();
        documents.MapGet(Wire.Candidates, DocumentReadEndpoints.Candidates);
        ApplicabilityEndpoints.Map(documents);
        ProofCaseEndpoints.Map(documents);
        documents.MapGet(Wire.Reviews, CandidateReviewEndpoints.List);
        documents.MapGet(Wire.ReviewAssertion, CandidateReviewEndpoints.Detail);
        documents.MapPost(Wire.ReviewDecisions, CandidateReviewEndpoints.Save).RequireAuthorization(Wire.JudgeWritePolicy)
            .WithMetadata(new JudgeWrite());
        documents.MapGet(Wire.IndexStatus, IndexInspectionEndpoints.Status);
        documents.MapGet(Wire.Chunks, IndexInspectionEndpoints.Chunks);
        documents.MapPost(Wire.Reindex, IndexInspectionEndpoints.Reindex).RequireAuthorization(Wire.AdminRole);
    }
}
