using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Project immutable page text or CSV cells as private, source-located observations only.</summary>
internal static class PublishedTextObservations
{
    /// <summary>Append observed rows and omissions from the stored publication of id, honoring cancellation.</summary>
    internal static void Read(Guid id, JsonElement root, List<ObservationRow> rows, HashSet<string> issues, CancellationToken ct)
    {
        List<ObservationEvidence> cells = [];
        HashSet<int> seenPages = [];
        int ordinal = 0;
        foreach (var fragment in root.GetProperty(WireFields.Fragments).EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            ordinal++;
            var source = fragment.GetProperty(WireFields.Locator);
            var kind = source.GetProperty(WireFields.Kind).GetString();
            var text = fragment.GetProperty(WireFields.Text).GetString() ?? string.Empty;
            if (kind == Wire.CsvCell && Position(source, WireFields.Row, out int row) &&
                Position(source, WireFields.Column, out int column))
            {
                cells.Add(new(new(Wire.CsvCell, Row: row, Column: column, Fragment: ordinal), text));
                continue;
            }
            if (kind != Wire.Page || !Position(source, Wire.Page, out int page) || page > Policy.MaxPages)
            {
                issues.Add(ObservationWire.UnmappedFields);
                continue;
            }

            if (text.Length > Policy.MaxTranscriptLength) throw new CandidateProjectionLimitException();
            if (string.IsNullOrWhiteSpace(text))
            {
                // Some OCR versions can retain word boxes even when their transcript is empty.
                if (!PublishedTextObservationsGeometry.Read(fragment, new(Wire.Page, Page: page, Fragment: ordinal),
                    text, rows, issues, ct)) AddUnread(new(Wire.Page, Page: page, Fragment: ordinal), rows, issues);
                seenPages.Add(page);
                continue;
            }
            var locator = new ObservationLocator(Wire.Page, Page: page, Fragment: ordinal);
            seenPages.Add(page);
            if (!PublishedTextObservationsGeometry.Read(fragment, locator, text, rows, issues, ct))
                PublishedTextObservationsTranscript.Read(locator, text, rows, issues, ct);
        }

        bool nativeCsv = root.GetProperty(WireFields.ReaderVersion).GetString() == Wire.CsvVersion;
        if (nativeCsv) PublishedTextObservationsCsv.IncludeBlanks(root, cells);
        PublishedTextObservationsCsv.Read(cells, rows, issues, ct, nativeCsv);
        ReadUnreadPages(root, seenPages, rows, issues, ct);
        PublishedInvoiceObservations.Read(root, rows, issues, ct);
        if (root.GetProperty(WireFields.ReaderVersion).GetString() == Wire.LocalPdfVersion)
            PublishedDocumentHeaders.Read(root, rows, ct);
        PublishedPrintedBomObservations.Read(root, rows, ct);
    }

    /// <summary>Record a physical line or table row with issue codes rather than promising a complete reading.</summary>
    internal static void Add(List<ObservationRow> rows, HashSet<string> issues, ObservationLocator locator,
        IReadOnlyList<ObservationField> fields, bool header = false, bool table = false)
    {
        if (rows.Count >= Policy.MaxCandidateAssertions) throw new CandidateProjectionLimitException();
        List<string> local = [];
        var anchor = fields.FirstOrDefault(field => OcrTableCandidates.IsAnchor(field.Field) &&
            field.Status == CandidateLexicon.Candidate && field.Normalized is not null);
        var typed = fields.Any(field => field.Field != ObservationWire.SourceText);
        bool declaration = fields.Any(field => field is { Field: CandidateFields.DocumentType, Status: CandidateLexicon.Candidate,
            Normalized: ProductWire.OriginCertificate or ProductWire.SupplierDeclaration });
        bool originStatement = fields.Any(field => field.Field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin);
        bool record = anchor is not null && fields.Any(field => field.Field != anchor.Field &&
            field.Field != ObservationWire.SourceText && field.Status != ObservationWire.Missing);
        var kind = header ? ObservationWire.Header
            : record ? declaration ? ObservationWire.Declaration : originStatement ? ObservationWire.SourceRow : ObservationWire.Material
            : typed && !table ? ObservationWire.DocumentContext : ObservationWire.SourceRow;
        if (!header && fields.Any(field => field.Status == ObservationWire.Missing)) local.Add(ObservationWire.MissingFields);
        if (!header && fields.Any(field => field.Status is CandidateLexicon.Unresolved or CandidateLexicon.Conflict))
            local.Add(ObservationWire.Uncertain);
        if (!typed && !header) local.Add(ObservationWire.Unattributed);
        if (table && !record) local.Add(ObservationWire.PossibleCrop);
        if (typed && fields.Any(field => field.Field == ObservationWire.SourceText)) local.Add(ObservationWire.UnmappedFields);
        issues.UnionWith(local);
        var key = Key(locator);
        rows.Add(new(key, kind, kind == ObservationWire.Declaration ? key : null,
            anchor?.Literal ?? fields.FirstOrDefault(field => field.Literal?.Length is > 0 and <= Policy.MaxCandidateValue)?.Literal,
            locator, fields, local));
    }

    /// <summary>Accept a finite positive integral one-based coordinate from the publication field.</summary>
    private static bool Position(JsonElement source, string name, out int position)
    {
        position = 0;
        return source.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out position) && position > 0;
    }

    /// <summary>Surface unread original pages with a physical page pointer, never with guessed text or fragment ordinal.</summary>
    private static void ReadUnreadPages(JsonElement root, HashSet<int> seenPages, List<ObservationRow> rows,
        HashSet<string> issues, CancellationToken ct)
    {
        if (!root.TryGetProperty(WireFields.Warnings, out var warnings) || warnings.ValueKind != JsonValueKind.Array) return;
        HashSet<int> flagged = [];
        foreach (var warning in warnings.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            if (warning.ValueKind != JsonValueKind.Object ||
                !warning.TryGetProperty(WireFields.Locator, out var source) || source.ValueKind != JsonValueKind.Object ||
                !Position(source, Wire.Page, out int page) || page > Policy.MaxPages ||
                seenPages.Contains(page) || !flagged.Add(page)) continue;
            AddUnread(new(Wire.Page, Page: page), rows, issues);
        }
    }

    /// <summary>Publish an empty located row without guessing literal text for the supplied page or fragment.</summary>
    private static void AddUnread(ObservationLocator locator, List<ObservationRow> rows, HashSet<string> issues)
    {
        issues.Add(Errors.NoReadableText.Code);
        rows.Add(new(Key(locator), ObservationWire.SourceRow, null, null, locator, [], [Errors.NoReadableText.Code]));
    }

    /// <summary>Key by physical page, fragment and either transcript line or visual band, never by content.</summary>
    internal static string Key(ObservationLocator locator) => locator.Kind == Wire.CsvCell
        ? locator.Column is { } column
            ? FormattableString.Invariant($"{locator.Kind}/{locator.Row}/{column}")
            : FormattableString.Invariant($"{locator.Kind}/{locator.Row}")
        : FormattableString.Invariant($"{locator.Kind}/{locator.Page}/{locator.Fragment}/{locator.Line}/{locator.Row}");
}
