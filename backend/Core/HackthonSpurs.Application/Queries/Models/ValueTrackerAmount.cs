namespace HackthonSpurs.Application.Queries;

/// <summary>A source-stated amount and its own explicit currency and unit basis; not an approval or conversion.</summary>
public sealed record ValueTrackerAmount(decimal Amount, string Currency, string Basis, ValueTrackerCitation Source);
