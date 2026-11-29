namespace HackthonSpurs.Application.Queries;

/// <summary>Identify one physical row in its exact immutable published observation generation.</summary>
public sealed record ProofCaseSelector(Guid DocumentId, int ProjectionVersion, string RowKey);
