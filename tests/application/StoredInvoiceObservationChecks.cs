using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Falsify mistaken invoice joins against independently valued stored-transcript witnesses.</summary>
internal static class StoredInvoiceObservationChecks
{
    private const string Invoice = """
        MUESTRA DE PRUEBA / SIN VALOR COMERCIAL
        Factura de materiales
        Factura: SYN-F244
        Fecha: 19 de octubre de 2026

        | PROVEEDOR | Proveedor Inventado |
        | --- | --- |
        | COMPRADOR | Comprador Inventado |

        | DETALLE DEL SUMINISTRO |  |
        | --- | --- |
        | Descripción | Placa de ensayo |
        | Código de pieza | SYN-PL-77 |
        | Lote | SYN-L-12 |
        | País de origen declarado | Canadá |
        | Cantidad | 4 unidades |
        | Precio unitario | CAD 7.25 |
        | Total facturado | CAD 29.00 |
        Datos ficticios para pruebas de lectura documental.
        1 / 1
        """;

    /// <summary>Check the independently expected invoice, deterministic citations and rejection of false record boundaries.</summary>
    internal static void Run()
    {
        var projected = Project(Invoice);
        var material = projected.Rows.Single(item => item.Kind == ObservationWire.Material);
        Check.Require(projected.Outcome == ObservationWire.Available &&
            projected.Issues.Contains(ObservationWire.Unattributed) &&
            projected.Rows.Any(row => row.Issues.Contains(ObservationWire.Unattributed)) &&
            projected.Issues.Contains(Errors.OcrRecordBoundariesUnverified.Code) &&
            !projected.Rows.Any(row => row.Kind == ObservationWire.Declaration),
            "A complete invoice is available while retaining the whole OCR warning and physical row details without proving origin.");
        Check.Require(material.RowKey == "page/1/1/13//invoice-item" && material.ScopeKey is null &&
            material.Locator is { Page: 1, Fragment: 1, Line: 13, Row: null } &&
            projected.Rows[^1] == material &&
            projected.Rows.Take(projected.Rows.Count - 1).Any(row => row.RowKey == "page/1/1/13/" &&
                row.Fields.All(field => field.Field == ObservationWire.SourceText)),
            "The appended material has a distinct coordinate-derived key; the independently located raw row remains.");
        Has(material, CandidateFields.DocumentType, "Factura de materiales", "supplier_invoice", null, 2);
        Has(material, CandidateFields.InvoiceNumber, "SYN-F244", "SYN-F244", null, 3);
        Has(material, CandidateFields.DocumentDate, "19 de octubre de 2026", "2026-10-19", null, 4);
        Has(material, CandidateFields.Supplier, "Proveedor Inventado", "Proveedor Inventado", null, 6);
        Has(material, CandidateLexicon.Description, "Placa de ensayo", "Placa de ensayo", null, 12);
        Has(material, CandidateFields.PartId, "SYN-PL-77", "SYN-PL-77", null, 13);
        Has(material, CandidateFields.LotId, "SYN-L-12", "SYN-L-12", null, 14);
        Has(material, CandidateFields.DeclaredOrigin, "Canadá", "CA", null, 15);
        Has(material, CandidateFields.Quantity, "4 unidades", "4", "ea", 16);
        Has(material, CandidateFields.UnitCost, "CAD 7.25", "7.25", "CAD", 17);
        Has(material, CandidateFields.ExtendedCost, "CAD 29.00", "29.00", "CAD", 18);

        foreach (string unclear in new[] {
            Invoice.Replace("DETALLE DEL SUMINISTRO", "OTRO BLOQUE"),
            Invoice.Replace("| Código de pieza | SYN-PL-77 |", "Código de pieza\nSYN-PL-77"),
            Invoice.Replace("| Lote | SYN-L-12 |", "| Código de pieza | SYN-OTHER |\n| Lote | SYN-L-12 |"),
            Invoice.Replace("| Lote | SYN-L-12 |", "| Lote | SYN-L-12 | otro |"),
            Invoice.Replace("| Lote | SYN-L-12 |", "| Lote | SYN-L-12 ||"),
            Invoice.Replace("| Cantidad | 4 unidades |", "| Flete | CAD 4.00 |\n| Cantidad | 4 unidades |"),
            Invoice.Replace("Datos ficticios", "| Código de pieza | SYN-OTHER |\nDatos ficticios")
        })
            Check.Require(Project(unclear).Rows.All(row => row.Kind != ObservationWire.Material),
                "Do not combine repeated labels, clip missing coordinates or skip unknown breakdowns.");
        Check.Require(Project(Invoice, continuation: true).Rows.All(row => row.Kind != ObservationWire.Material),
            "A second fragment or page prevents treating a whole invoice total as one material.");
        foreach (string unmatched in new[] { "CAD 30.00", "USD 29.00", "$29.00", "CAD 29.000000000000000000001" })
        {
            var checkedInvoice = Project(Invoice.Replace("CAD 29.00", unmatched));
            var mismatch = checkedInvoice.Rows.Single(row => row.Kind == ObservationWire.Material);
            Check.Require(checkedInvoice.Outcome == ObservationWire.Partial &&
                mismatch.Fields.All(field => field.Field != CandidateFields.ExtendedCost) &&
                mismatch.Issues.Contains(ObservationWire.MissingPriceBasis),
                "A printed total that cannot be attributed exactly stays only in the original lines, never an item cost.");
        }
        foreach (var source in new[] {
            Invoice.Replace("Fecha: 19 de octubre de 2026", string.Empty),
            Invoice.Replace("Proveedor Inventado", string.Empty),
            Invoice.Replace("Canadá", "Inconnu")
        })
            Check.Require(Project(source).Outcome != ObservationWire.Available,
                "Missing or unresolved invoice fields never count as OK.");
        CheckPartyTable();
        var warned = Project(Invoice, extraWarning: Errors.NoReadableText.Code);
        Check.Require(warned.Outcome == ObservationWire.Partial && warned.Issues.Contains(Errors.NoReadableText.Code),
            "An actionable technical warning remains partial even if all located article fields are complete.");
    }

    /// <summary>Exercise a bounded horizontal role table, not a guessed name from an adjacent buyer or role heading.</summary>
    private static void CheckPartyTable()
    {
        var horizontal = Invoice.Replace("| PROVEEDOR | Proveedor Inventado |", "| PROVEEDOR | COMPRADOR |")
            .Replace("| COMPRADOR | Comprador Inventado |", "| Fábrica de Ensayo | Taller de Prueba |");
        var projection = Project(horizontal);
        var supplier = projection.Rows.Single(row => row.Kind == ObservationWire.Material).Fields
            .Single(field => field.Field == CandidateFields.Supplier);
        Check.Require(projection.Outcome is ObservationWire.Available && supplier is
            { Literal: "Fábrica de Ensayo", Normalized: "Fábrica de Ensayo", Status: CandidateLexicon.Candidate,
                Evidence: [{ Locator: { Page: 1, Fragment: 1, Line: 8 }, Excerpt: "| Fábrica de Ensayo | Taller de Prueba |" },
                    { Locator: { Page: 1, Fragment: 1, Line: 6 }, Excerpt: "| PROVEEDOR | COMPRADOR |" }] },
            "The supplier is the first data cell, pinned to the physical source row and its distinct role header.");

        var repair = InvoiceSupplierRepairPlan.From(projection);
        Check.Require(repair is { Corrected: var replacement, Before: var before } && replacement == supplier
            && before[^1].Fields[repair.FieldOrdinal - 1] is
                { Literal: "COMPRADOR", Evidence: [{ Locator.Line: 6, Excerpt: "| PROVEEDOR | COMPRADOR |" }] }
            && InvoiceSupplierRepairPlan.From(Project(Invoice)) is null,
            "The surgical repair expects only the precise historical heading value, never an already valid direct supplier.");
        foreach (string invalid in new[] {
            horizontal.Replace("| --- | --- |", "| not a ruler | --- |"),
            horizontal.Replace("Fábrica de Ensayo", string.Empty),
            horizontal.Replace("Fábrica de Ensayo", "Comprador"),
            horizontal.Replace("Fábrica de Ensayo", "Código de pieza"),
            horizontal.Replace("| Fábrica de Ensayo | Taller de Prueba |", "| Fábrica de Ensayo | Taller de Prueba | Otro |"),
            horizontal.Replace("| PROVEEDOR | COMPRADOR |", "Proveedor: Comprador"),
            horizontal.Replace("| PROVEEDOR | COMPRADOR |", "| COMPRADOR | PROVEEDOR |"),
            horizontal.Replace("Factura: SYN-F244", "Factura: SYN-F244\nProveedor: Nombre Conflicto"),
        })
            Check.Require(Project(invalid).Rows.Where(row => row.Kind == ObservationWire.Material)
                .All(row => row.Fields.All(field => field.Field != CandidateFields.Supplier)),
                "Broken, duplicate and reversed role tables must not publish a supplier.");
    }

    /// <summary>Check meaning, preservation of the source literal and the original transcript line for field of the item.</summary>
    private static void Has(ObservationRow item, string field, string literal, string normalized, string? unit, int line)
    {
        var value = item.Fields.Single(f => f.Field == field);
        Check.Require(value.Status == CandidateLexicon.Candidate && value.Literal == literal && value.Normalized == normalized &&
            value.Unit == unit && value.Evidence is [{ Locator: { Page: 1, Fragment: 1, Line: var cited }, Excerpt: var source }] &&
            cited == line && source.Contains(literal, StringComparison.Ordinal),
            $"An invoice must retain literal, normalized value and own physical line for {field}.");
    }

    /// <summary>Project text with optional continuation and a separate stored diagnostic, without running OCR.</summary>
    private static ObservationProjection Project(string text, bool continuation = false, string? extraWarning = null)
    {
        var id = Guid.NewGuid();
        object[] fragments = continuation
            ? [Page(1, text), Page(2, "Independent page not associated with a first-page item.")] : [Page(1, text)];
        return DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.SpurPrefix + "synthetic",
            fragments, warnings = new[] { Errors.OcrRecordBoundariesUnverified.Code, extraWarning }
                .OfType<string>().Select(code => new { code })
        }), default);
    }

    /// <summary>Place observed text on one explicit page without asserted word boxes or database state.</summary>
    private static object Page(int page, string text) => new { locator = new { kind = Wire.Page, page }, text };
}
