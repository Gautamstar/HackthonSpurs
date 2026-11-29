using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Documents.Persistence.Commands;
using HackthonSpurs.Documents.Persistence.Queries;

namespace HackthonSpurs.Api.Composition;

/// <summary>Compose the private continuation read and command ports without changing underlying evidence or session ownership.</summary>
internal static class WorkContinuationComposition
{
    /// <summary>Register scoped continuation adapters and use cases in services.</summary>
    internal static void Register(IServiceCollection services)
    {
        services.AddScoped<IWorkContinuationReads, PostgresWorkContinuationReads>();
        services.AddScoped<IWorkContinuationWriter, PostgresWorkContinuationWriter>();
        services.AddScoped<WorkContinuationTargetResolver>();
        services.AddScoped<ReadWorkContinuation>();
        services.AddScoped<SaveWorkContinuation>();
    }
}
