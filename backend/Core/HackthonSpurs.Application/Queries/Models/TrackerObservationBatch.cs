namespace HackthonSpurs.Application.Queries;

/// <summary>One verified native workbook scope/header and the retained physical inputs within its column bounds.</summary>
public sealed record TrackerObservationBatch(Guid DocumentId, string Sheet, string ProductKey, string Revision,
    int HeaderRow, int Block, int LastColumn, int LineColumn, int PartColumn, IReadOnlyList<TrackerObservationAnchor> Rows);
