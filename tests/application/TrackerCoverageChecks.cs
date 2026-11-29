using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Check the material denominator independently of native parsing and documentary qualification.</summary>
internal static class TrackerCoverageChecks
{
    /// <summary>Check homogeneous values, missing costs, structural omissions, and the zero denominator.</summary>
    internal static void Run()
    {
        var regional = Line(21m, TrackerWire.Regional);
        var nonRegional = Line(15m, TrackerWire.NonRegional);
        var unknown = Line(23m, TrackerWire.Unknown);
        var complete = TrackerMaterialCoverage.Calculate([regional, nonRegional, unknown], true);
        Check.Require(complete is { DenominatorComplete: true, Currency: "CAD", TotalValue: 59m,
            KnownValue: 59m, RegionalValue: 21m, NonRegionalValue: 15m, UnknownOriginValue: 23m,
            EvidenceCoveragePercent: 61.02m, RegionalEvidencePercent: 35.59m, CostedLineCount: 3, MissingCostLineCount: 0 },
            "Documented origin covers regional and non-regional claims, while demonstrated regional value is separate.");

        var tied = new[] { regional, unknown, unknown };
        Check.Require(TrackerMaterialCoverage.PriorityIndex(tied, TrackerMaterialCoverage.Calculate(tied, true)) == 1,
            "Priority uses decimal magnitude and preserves the first physical row on equal amounts.");
        var zeroOnlyUnknown = new[] { regional, Line(0m, TrackerWire.Unknown) };
        Check.Require(TrackerMaterialCoverage.PriorityIndex(zeroOnlyUnknown, TrackerMaterialCoverage.Calculate(zeroOnlyUnknown, true)) is null,
            "A genuine zero-cost unknown row stays visible but never becomes a gap ranked by positive value.");
        var incomplete = new[] { unknown, Line(null, TrackerWire.Unknown) };
        Check.Require(TrackerMaterialCoverage.PriorityIndex(incomplete, TrackerMaterialCoverage.Calculate(incomplete, true)) is null,
            "Missing costs prevent a comparable value ranking even when another row has positive cost.");

        var alternateBasis = regional with { ExtendedCost = regional.ExtendedCost! with { Basis = ValueTrackerWire.PerInputUnit } };
        var partial = TrackerMaterialCoverage.Calculate([regional, unknown, alternateBasis, Line(null, TrackerWire.NonRegional)], true);
        Check.Require(partial is { DenominatorComplete: false, TotalValue: null, KnownValue: 44m,
            RegionalValue: 21m, NonRegionalValue: 0, UnknownOriginValue: 23m,
            EvidenceCoveragePercent: null, RegionalEvidencePercent: null, CostedLineCount: 2, MissingCostLineCount: 2 },
            "An input-unit cost or missing line cost cannot justify a complete denominator.");
        Check.Require(TrackerMaterialCoverage.Calculate([regional], false) is
            { DenominatorComplete: false, KnownValue: 21m, TotalValue: null, EvidenceCoveragePercent: null, RegionalEvidencePercent: null },
            "An unassigned physical BOM row must not result in a misleading percentage.");

        var mixed = TrackerMaterialCoverage.Calculate([regional, Line(11m, TrackerWire.NonRegional, "USD")], true);
        Check.Require(mixed is { DenominatorComplete: false, TotalValue: null, KnownValue: null, Currency: null,
            RegionalValue: null, NonRegionalValue: null, UnknownOriginValue: null, EvidenceCoveragePercent: null, RegionalEvidencePercent: null,
            Issue: TrackerWire.MaterialCurrencyMismatch },
            "Mixed native currencies must not be added, silently converted or selected by majority.");
        Check.Require(TrackerMaterialCoverage.Calculate([Line(0m, TrackerWire.Unknown)], true) is
            { DenominatorComplete: true, TotalValue: 0m, EvidenceCoveragePercent: null, RegionalEvidencePercent: null,
                Issue: TrackerWire.MaterialZeroDenominator },
            "A genuinely zero published amount is not a missing cost, but division by zero yields no metric.");
        Check.Require(TrackerMaterialCoverage.Calculate([Line(decimal.MaxValue, TrackerWire.Regional), unknown], true) is
            { DenominatorComplete: false, KnownValue: null, Issue: TrackerWire.MaterialValueOutOfBounds },
            "An out-of-range sum is a missing metric, not an unhandled exception or a saturated amount.");
    }

    /// <summary>Build one synthetic row with optional amount and a single documentary classification.</summary>
    private static TrackerInput Line(decimal? amount, string status, string currency = "CAD")
    {
        var citation = new ValueTrackerCitation(Guid.NewGuid(), "SYNTH", ["A6", "G6"]);
        return new("10", "PIN", null, 1m, "EA", null, null, null, null,
            amount is { } cost ? new(cost, currency, ValueTrackerWire.MaterialPerFinishedUnit, citation) : null,
            citation, null, status, null, null, []);
    }
}
