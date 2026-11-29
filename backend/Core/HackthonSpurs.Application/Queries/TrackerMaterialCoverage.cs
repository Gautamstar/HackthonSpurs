using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Compute conservative value-weighted evidence coverage over one homogeneous material basis.</summary>
public static class TrackerMaterialCoverage
{
    /// <summary>Use only native extended material values in lines; bomInputsComplete excludes any structurally partial BOM.</summary>
    public static TrackerCoverage Calculate(IReadOnlyList<TrackerInput> lines, bool bomInputsComplete)
    {
        var comparable = lines.Where(line => line.ExtendedCost is
            { Basis: ValueTrackerWire.MaterialPerFinishedUnit, Amount: >= 0, Currency: { Length: 3 } currency } &&
            currency.All(char.IsAsciiLetterUpper)).ToArray();
        var currencies = comparable.Select(line => line.ExtendedCost!.Currency).Distinct(StringComparer.Ordinal).ToArray();
        int missing = lines.Count - comparable.Length;
        if (currencies.Length != 1)
            return Unavailable(comparable.Length, missing,
                currencies.Length > 1 ? TrackerWire.MaterialCurrencyMismatch : null);

        decimal regional, nonRegional, unknown, known;
        try
        {
            regional = Sum(comparable, TrackerWire.Regional);
            nonRegional = Sum(comparable, TrackerWire.NonRegional);
            unknown = comparable.Where(line => line.OriginStatus is not (TrackerWire.Regional or TrackerWire.NonRegional))
                .Sum(line => line.ExtendedCost!.Amount);
            known = regional + nonRegional + unknown;
        }
        catch (OverflowException)
        {
            return Unavailable(comparable.Length, missing, TrackerWire.MaterialValueOutOfBounds);
        }

        bool complete = bomInputsComplete && missing == 0;
        decimal? denominator = complete && known > 0 ? known : null;
        return new(currencies[0], complete, complete ? known : null, known, regional, nonRegional, unknown,
            Percent(regional + nonRegional, denominator), Percent(regional, denominator),
            comparable.Length, missing, complete && known == 0 ? TrackerWire.MaterialZeroDenominator : null);
    }

    /// <summary>Identify the largest comparable unknown amount within the complete result, preserving physical ties.</summary>
    public static int? PriorityIndex(IReadOnlyList<TrackerInput> lines, TrackerCoverage coverage)
    {
        if (!coverage.DenominatorComplete || coverage.TotalValue is not > 0) return null;
        int? priority = null;
        decimal largest = 0;
        for (int index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.OriginStatus is TrackerWire.Regional or TrackerWire.NonRegional ||
                line.ExtendedCost is not { Basis: ValueTrackerWire.MaterialPerFinishedUnit, Amount: > 0 } cost ||
                cost.Currency != coverage.Currency || priority is not null && cost.Amount <= largest) continue;
            priority = index;
            largest = cost.Amount;
        }
        return priority;
    }

    /// <summary>Report the numerator's rounded percentage only for a complete positive denominator.</summary>
    private static decimal? Percent(decimal numerator, decimal? denominator) => denominator is { } basis
        ? decimal.Round(numerator / basis * TrackerWire.PercentScale, TrackerWire.PercentDecimals, MidpointRounding.AwayFromZero)
        : null;

    /// <summary>Sum already comparable costs in the requested documentary origin class.</summary>
    private static decimal Sum(IEnumerable<TrackerInput> lines, string status) =>
        lines.Where(line => line.OriginStatus == status).Sum(line => line.ExtendedCost!.Amount);

    /// <summary>Preserve cost availability counts while withholding every combined value and percentage.</summary>
    private static TrackerCoverage Unavailable(int costed, int missing, string? issue) =>
        new(null, false, null, null, null, null, null, null, null, costed, missing, issue);
}
