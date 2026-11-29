namespace HackthonSpurs.Application.Queries;

/// <summary>Make recorded history and unconfirmed suggestions visibly different for the selected source.</summary>
public sealed record ApplicabilityView(ApplicabilityReference Source, DateOnly AsOf, string LookupState,
    IReadOnlyList<ApplicabilityRecordedUse> RecordedUses, IReadOnlyList<ApplicabilitySuggestion> Suggestions, bool Truncated);
