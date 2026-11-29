using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Require real native column geometry and never substitute the buyer or an adjacent line for an invoice value.</summary>
internal static class NativeInvoiceChecks
{
    /// <summary>Compare one native fixture with independent word boxes and mutations of its source alignment.</summary>
    internal static void Run()
    {
        var good = Project();
        var item = good.Rows.Single(r => r.Kind == ObservationWire.Material);
        Check.Require(good.Outcome == ObservationWire.Available &&
            item.Fields.Any(f => f.Field == CandidateFields.Supplier && f.Literal == "Proveedor Azul" &&
                f.Evidence is [{ Locator.Line: 5 }]) &&
            item.Fields.Any(f => f.Field == CandidateFields.ExtendedCost && f.Normalized == "24.00" && f.Unit == "CAD") &&
            item.Fields.Any(f => f.Field == CandidateFields.PartId && f.Normalized == "SYN-310"),
            "Use the cited left supplier, not the buyer, and the reconciled native invoice amount.");
        foreach (var change in new[] { "shift", "mismatch", "noBoxes", "continuation" })
            Check.Require(Project(change).Rows.All(r => r.Kind != ObservationWire.Material),
                "Never infer two invoice columns from whitespace, missing words, misaligned rows or unassigned continuations.");
    }

    /// <summary>Build a synthetic native reading; change optionally invalidates a single boundary witness.</summary>
    private static ObservationProjection Project(string change = "")
    {
        string[][] cells = [
            ["Factura de materiales"], ["Factura: SYN-13"], ["Fecha: 19 de octubre de 2026"],
            ["PROVEEDOR","COMPRADOR"], ["Proveedor Azul","Comprador Verde"], ["DETALLE DEL SUMINISTRO"],
            ["Descripción","Placa sintética"], ["Código de pieza","SYN-310"], ["Lote","LT-99"],
            ["País de origen declarado","Canadá"], ["Cantidad","3 unidades"], ["Precio unitario","CAD 8.00"],
            ["Total facturado","CAD 24.00"]
        ];
        if (change == "continuation") cells = [.. cells, ["Otro suministro sin identificar"]];
        List<object> words = [];
        for (int i = 0; i < cells.Length; i++)
            for (int j = 0; j < cells[i].Length; j++)
            {
                int x = 10 + j * 260 + (change == "shift" && i == 4 && j == 1 ? 50 : 0);
                foreach (var token in cells[i][j].Split(' '))
                {
                    words.Add(new { text = token, x, y = 30 * i, width = token.Length * 5, height = 12 });
                    x += token.Length * 5 + 4;
                }
            }
        var text = string.Join('\n', cells.Select(c => string.Join(' ', c)));
        if (change == "mismatch") text = text.Replace("Azul", "Otro");
        var id = Guid.NewGuid();
        return DocumentObservationParser.Project(id, JsonSerializer.Serialize(new { documentId = id, version = Wire.Version,
            readerVersion = Wire.LocalPdfVersion, warnings = Array.Empty<string>(), fragments = new[] {
                new { locator = new { kind = Wire.Page, page = 1 }, text, words = change == "noBoxes" ? [] : words } } }), default);
    }
}
