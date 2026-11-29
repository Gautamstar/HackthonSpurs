using System.Text.Json;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read explicit BOM and costing receipts without rereading originals or treating transcription as reviewed evidence.</summary>
/// <param name="documents">Existing durable reading publication queries.</param>
public sealed class NativeBomProjection(IDocumentReads documents)
{
    /// <summary>Discover scopes with exact printed product and released revision in the selected BOM receipt.</summary>
    public async Task<ReviewResult<IReadOnlyList<ValueTrackerScope>>> DiscoverAsync(Guid bomDocumentId, CancellationToken ct)
    {
        var source = await ReadAsync(bomDocumentId, ct);
        if (source.Error is not null) return new(Error: source.Error);
        var sheets = source.Value!.Select(item => ValueTrackerBomTables.Find(bomDocumentId, item.Key, item.Value, ct));
        return new(sheets.OfType<ValueTrackerBomSheet>().Select(sheet => sheet.Scope).ToArray());
    }

    /// <summary>Project a specific printed revision of productKey from the selected receipts, respecting cancellation.</summary>
    public async Task<ReviewResult<NativeBomProjectionResult>> ProjectAsync(string productKey, string revision, Guid bomDocumentId,
        Guid? costingDocumentId, CancellationToken ct)
    {
        var source = await ReadAsync(bomDocumentId, ct);
        if (source.Error is not null) return new(Error: source.Error);
        var bom = source.Value!.TryGetValue(productKey, out var cells) ? ValueTrackerBomTables.Find(bomDocumentId, productKey, cells, ct) : null;
        if (bom?.Scope.Revision != revision) bom = null;
        var inputs = bom is null ? [] : bom.Rows.Select(row => ValueTrackerBomTables.Input(bom, row)).ToArray();
        bool inputsComplete = bom?.InputsComplete == true && inputs.Length > 0;

        List<string> issues = [];
        if (bom is null) issues.Add(ValueTrackerWire.BomScopeUnconfirmed);
        else if (!inputsComplete) issues.Add(ValueTrackerWire.BomInputsIncomplete);
        if (inputs.Any(row => row.ExtendedCost is null)) issues.Add(ValueTrackerWire.BomInputCostUnavailable);
        var bomRevision = bom is null ? null : new ValueTrackerRevision(bom.Scope.Revision,
            bom.Scope.DrawingId, bom.Scope.Status, bom.Scope.Source);
        var result = new NativeBomProjectionResult(bomRevision, inputs, null, ValueTrackerWire.NotSelected, issues, inputsComplete)
        {
            CostBasisDate = bom is not null ? TrackerPrintedBasis.Date(bom, cells!) : null,
            ObservationBatch = bom is not null && inputs.Length > 0 ? ObservationBatch(bom, inputs) : null
        };
        if (costingDocumentId is not { } costingId) return new(result);

        var costing = await ReadAsync(costingId, ct);
        if (costing.Error is not null) return new(Error: costing.Error);
        var (amount, costRevision) = ValueTrackerCosting.Find(costingId, costing.Value!, productKey, ct);
        var (compatibility, issue) = amount is null ? (ValueTrackerWire.Unavailable, ValueTrackerWire.CostingUnavailable)
            : costRevision is null || bom is null ? (ValueTrackerWire.RevisionUnconfirmed, ValueTrackerWire.CostingRevisionUnconfirmed)
            : costRevision != revision ? (ValueTrackerWire.RevisionMismatch, ValueTrackerWire.CostingRevisionMismatch)
            : (ValueTrackerWire.RevisionMatched, null);
        if (issue is not null) issues.Add(issue);
        return new(result with { FinishedUnitCost = amount, CostCompatibility = compatibility });
    }

    /// <summary>Capture exactly the selected BOM block's header anchors and the first real data cell in each physical input.</summary>
    private static TrackerObservationBatch ObservationBatch(ValueTrackerBomSheet bom, IReadOnlyList<ValueTrackerInput> inputs)
    {
        var header = bom.Header;
        var scope = bom.Scope;
        var rows = inputs.Select((input, index) => new TrackerObservationAnchor(input.Row, bom.Rows[index]
            .FirstOrDefault(cell => cell.Column >= header.FirstColumn && cell.Column <= header.LastColumn)?.Column,
            input.LineId, input.PartId)).ToArray();
        return new(scope.Source.DocumentId, scope.Source.Sheet, scope.ProductKey, scope.Revision, header.Row,
            header.FirstColumn, header.LastColumn, header.Fields[CandidateFields.LineId].Cell.Column,
            header.Fields[CandidateFields.PartId].Cell.Column, rows);
    }

    /// <summary>Preserve receipt availability and decode only matching published native receipts; invalid source shapes yield no cells.</summary>
    private async Task<ReviewResult<Dictionary<string, List<WorkbookCandidateCell>>>> ReadAsync(Guid id, CancellationToken ct)
    {
        var publication = await documents.GetResultAsync(id, ct);
        return publication switch
        {
            null => new(Error: Errors.DocumentNotFound),
            { Availability: ReadingAvailability.Pending } => new(Error: Errors.ResultNotReady),
            { Availability: ReadingAvailability.Failed } => new(Error: Errors.ProcessingFailed),
            { ResultJson: { } json } => new(ReadNative(id, json, ct)),
            _ => new([])
        };
    }

    /// <summary>Reject mismatched, unsupported or malformed stored JSON rather than reading sources by name or guessing locators.</summary>
    private static Dictionary<string, List<WorkbookCandidateCell>> ReadNative(Guid id, string json, CancellationToken ct)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = Policy.ReadingDepth });
            var root = document.RootElement;
            if (root.GetProperty(WireFields.DocumentId).GetGuid() != id ||
                root.GetProperty(WireFields.Version).GetString() != Wire.Version ||
                root.GetProperty(WireFields.ReaderVersion).GetString() != Wire.WorkbookVersion) return [];
            var fragments = root.GetProperty(WireFields.Fragments);
            return fragments.GetArrayLength() <= Policy.MaxWorkbookCells
                ? WorkbookPublishedCells.Read(root, fragments, ct, retainUnusable: true) : [];
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentException)
        {
            return [];
        }
    }
}
