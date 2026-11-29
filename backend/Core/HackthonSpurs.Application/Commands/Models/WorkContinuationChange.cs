using System.Text.Json.Serialization;
using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>Explicitly save one private target or clear it with a required null target.</summary>
public sealed record WorkContinuationChange([property: JsonRequired] Guid OperationId,
    [property: JsonRequired] int ExpectedVersion, [property: JsonRequired] WorkContinuationTarget? Target);
