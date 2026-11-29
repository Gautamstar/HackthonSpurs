using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Identify the sole known historical supplier error and exact expected old projection for one receipt.</summary>
public sealed record InvoiceSupplierRepairPlan(IReadOnlyList<ObservationRow> Before, string RowKey,
    int FieldOrdinal, ObservationField Corrected)
{
    /// <summary>Calculate the precise old supplier generated from the heading and the new candidate from its own source.</summary>
    /// <param name="projection">Fresh projection of the same fingerprint-matched immutable saved result.</param>
    public static InvoiceSupplierRepairPlan? From(ObservationProjection projection)
    {
        if (projection is not { Outcome: ObservationWire.Available or ObservationWire.Partial } ||
            projection.Rows.Count < 2 || projection.ObservedRows != projection.Rows.Count ||
            projection.Rows[^1] is not { Kind: ObservationWire.Material, ScopeKey: null } row ||
            !row.RowKey.EndsWith(InvoiceObservation.ItemKeySuffix, StringComparison.Ordinal) ||
            projection.Rows.Count(item => item.Kind == ObservationWire.Material) != 1)
            return null;
        var fields = row.Fields.ToArray();
        int index = Array.FindIndex(fields, field => field.Field == CandidateFields.Supplier);
        if (index < 0 || fields[index] is not { Status: CandidateLexicon.Candidate,
            Evidence: [var value, var header] } corrected || corrected.Literal is null ||
            value.Locator is not { Page: 1, Fragment: 1, Line: > 0 } ||
            header.Locator is not { Page: 1, Fragment: 1, Line: > 0 } ||
            value.Locator.Line != header.Locator.Line + 2 ||
            !PublishedInvoiceObservations.TryPair(header.Excerpt.Trim(), out _, out var buyer) ||
            !InvoiceObservation.BuyerHeadings.Split('|').Contains(buyer, StringComparer.OrdinalIgnoreCase) ||
            !PublishedInvoiceObservations.TryPair(value.Excerpt.Trim(), out var supplier, out _) ||
            supplier != corrected.Literal)
            return null;
        var prior = PublishedInvoiceObservations.Create(CandidateFields.Supplier, buyer, header.Locator, header.Excerpt);
        fields[index] = prior;
        return new([.. projection.Rows.SkipLast(1), row with { Fields = fields }], row.RowKey, index + 1, corrected);
    }
}
