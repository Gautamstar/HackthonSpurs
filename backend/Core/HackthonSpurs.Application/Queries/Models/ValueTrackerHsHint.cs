namespace HackthonSpurs.Application.Queries;

/// <summary>The literal suggested input HS code and exact source cells, not a reviewed or finished-goods classification.</summary>
public sealed record ValueTrackerHsHint(string Value, ValueTrackerCitation Source);
