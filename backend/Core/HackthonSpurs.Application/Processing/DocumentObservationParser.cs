using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Interpret a bounded immutable reading without opening the source, changing review or contacting a provider.</summary>
public static class DocumentObservationParser
{
    /// <summary>Return located provisional rows or an explicit non-success outcome for the expected receipt and stored result.</summary>
    /// <param name="receiptId">Opaque identity on the owning receipt.</param>
    /// <param name="resultJson">Existing technical publication; never an original or a new OCR request.</param>
    /// <param name="cancellationToken">Stop bounded parsing at worker cancellation.</param>
    public static ObservationProjection Project(Guid receiptId, string resultJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (resultJson.Length > ObservationWire.MaxJsonChars) return Unavailable(ObservationWire.Limit);
        try
        {
            using var doc = JsonDocument.Parse(resultJson, new JsonDocumentOptions { MaxDepth = Policy.ReadingDepth });
            var root = doc.RootElement;
            if (root.GetProperty(WireFields.DocumentId).GetGuid() != receiptId ||
                root.GetProperty(WireFields.Version).GetString() != Wire.Version) return Unavailable(ObservationWire.Invalid);
            var reader = root.GetProperty(WireFields.ReaderVersion).GetString();
            if (string.IsNullOrWhiteSpace(reader) || reader.Length > Policy.MaxCandidateValue) return Unavailable(ObservationWire.Invalid);
            var issues = new HashSet<string>(StringComparer.Ordinal);
            List<ObservationRow> rows = [];
            foreach (var warning in root.GetProperty(WireFields.Warnings).EnumerateArray())
            {
                var code = warning.GetProperty(Wire.Code).GetString();
                // Only known, bounded issue codes cross this diagnostic boundary; never use freeform messages.
                issues.Add(code is not null && Errors.ByCode.ContainsKey(code) ? code : ObservationWire.DocumentIssue);
            }
            if (root.GetProperty(WireFields.Fragments).GetArrayLength() > Policy.MaxWorkbookCells) return Unavailable(ObservationWire.Limit);
            if (reader == Wire.WorkbookVersion) WorkbookObservations.Read(receiptId, root, rows, issues, cancellationToken);
            else if (reader == Wire.LocalPdfVersion || reader == Wire.FixtureVersion || reader == Wire.CsvVersion ||
                reader.StartsWith(Wire.SpurPrefix, StringComparison.Ordinal) || reader.StartsWith(Wire.SpurTablePrefix, StringComparison.Ordinal))
                PublishedTextObservations.Read(receiptId, root, rows, issues, cancellationToken);
            else return Unavailable(ObservationWire.Unsupported, reader);
            if (rows.Count == 0) issues.Add(ObservationWire.NoRows);
            var hasTyped = rows.Any(row => row.Kind != ObservationWire.Header && row.Kind != ObservationWire.DocumentContext &&
                row.Fields.Any(f => f.Field != ObservationWire.SourceText && f.Literal is not null));
            var usable = issues.Count == 0 && rows.All(row => row.Issues.Count == 0) ||
                PublishedInvoiceObservations.HasCompleteBusinessResult(rows, issues);
            var outcome = !hasTyped ? ObservationWire.Unclassified : usable ? ObservationWire.Available : ObservationWire.Partial;
            return new(outcome, reader, issues.Order(StringComparer.Ordinal).ToArray(), rows.Count, rows);
        }
        catch (CandidateProjectionLimitException) { return Unavailable(ObservationWire.Limit); }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException or
            InvalidOperationException or ArgumentException or OverflowException)
        { return Unavailable(ObservationWire.Invalid); }
    }

    /// <summary>Report a bounded non-sensitive failure reason and known reader, never a successful empty table.</summary>
    private static ObservationProjection Unavailable(string reason, string? reader = null) =>
        new(ObservationWire.Unavailable, reader, [reason], 0, []);
}
