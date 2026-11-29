namespace HackthonSpurs.Application.Queries;

/// <summary>Like-for-like material values per finished unit, never an estimate of a missing denominator.</summary>
public sealed record TrackerCoverage(string? Currency, bool DenominatorComplete, decimal? TotalValue,
    decimal? KnownValue, decimal? RegionalValue, decimal? NonRegionalValue, decimal? UnknownOriginValue,
    decimal? EvidenceCoveragePercent, decimal? RegionalEvidencePercent,
    int CostedLineCount, int MissingCostLineCount, string? Issue);
