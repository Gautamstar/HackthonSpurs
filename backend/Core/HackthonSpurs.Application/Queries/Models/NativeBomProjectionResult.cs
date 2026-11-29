namespace HackthonSpurs.Application.Queries;

/// <summary>Read-only transcription of selected native sources, independently of human evidence decisions.</summary>
public sealed record NativeBomProjectionResult(ValueTrackerRevision? BomRevision, IReadOnlyList<ValueTrackerInput> Inputs,
    ValueTrackerAmount? FinishedUnitCost, string CostCompatibility, IReadOnlyList<string> Issues, bool BomInputsComplete)
{
    /// <summary>The independently printed date of the actual selected worksheet basis.</summary>
    internal TrackerCostBasisDate? CostBasisDate { get; init; }

    /// <summary>Preserve the exact observable native anchors without placing them on the public result.</summary>
    internal TrackerObservationBatch? ObservationBatch { get; init; }
}
