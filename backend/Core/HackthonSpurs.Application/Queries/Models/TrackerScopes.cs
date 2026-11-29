namespace HackthonSpurs.Application.Queries;

/// <summary>Recognized, separately cited product and revision choices of a selected BOM receipt.</summary>
public sealed record TrackerScopes(IReadOnlyList<ValueTrackerScope> Scopes);
