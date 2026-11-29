using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Remember only contiguous populated header spans; never import identities or units across a blank heading.</summary>
internal sealed class WorkbookObservationBands
{
    private readonly Dictionary<int, int> columns = [];
    private readonly Dictionary<int, Dictionary<int, WorkbookCandidateHeading>> headings = [];
    internal bool Multiple => headings.Count > 1;
    internal bool Ambiguous { get; private set; }

    /// <summary>Identify separately anchored blocks within the given physical header, in original column order.</summary>
    internal static WorkbookObservationBands? From(WorkbookCandidateCell[] cells)
    {
        var labels = cells.Select(ObservationCells.Heading).ToArray();
        if (labels.OfType<WorkbookCandidateHeading>().Select(label => label.Field).Distinct().Take(2).Count() < 2) return null;
        var result = new WorkbookObservationBands();
        int start = 0;
        for (int end = 1; end <= cells.Length; end++)
        {
            if (end < cells.Length && cells[end].Column == cells[end - 1].Column + 1) continue;
            var key = cells[start].Column;
            var block = labels[start..end].OfType<WorkbookCandidateHeading>().ToArray();
            var ambiguous = block.Length > Policy.MaxCandidateHeadingColumns || block.GroupBy(h => h.Field).Any(g => g.Count() > 1);
            result.Ambiguous |= ambiguous;
            result.headings[key] = ambiguous ? [] : block.ToDictionary(h => h.Cell.Column);
            for (int i = start; i < end; i++) result.columns[cells[i].Column] = key;
            start = end;
        }
        return result;
    }

    /// <summary>Group cells by their original header segment, isolating each unsupported out-of-band column.</summary>
    internal IEnumerable<(int Column, WorkbookCandidateCell[] Cells, Dictionary<int, WorkbookCandidateHeading> Headings)> Groups(
        WorkbookCandidateCell[] row)
    {
        foreach (var group in row.GroupBy(c => columns.GetValueOrDefault(c.Column, -c.Column)))
            yield return (group.Key, group.ToArray(), headings.GetValueOrDefault(group.Key) ?? []);
    }
}
