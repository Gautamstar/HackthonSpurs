namespace HackthonSpurs.Application.Queries;

/// <summary>Read-only transcription of selected native sources, independently of human evidence decisions.</summary>
public sealed record NativeBomProjectionResult(ValueTrackerRevision? BomRevision, IReadOnlyList<ValueTrackerInput> Inputs,
    ValueTrackerAmount? FinishedUnitCost, string CostCompatibility, IReadOnlyList<string> Issues, bool BomInputsComplete);
