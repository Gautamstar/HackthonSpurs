using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Use invented invoice shapes to exercise line boundaries, localized money and fail-closed invoice identity.</summary>
internal static class LocalizedInvoiceChecks
{
    private const string Bilingual = """
        Factura / Invoice FX-300
        Factura / Invoice No.
        FX-300
        Conceptos / Line Items
        | Partida / Item | Código / Part No. | Descripción / Description | Fracción / HS | Cantidad / Qty | Precio Unit. / Unit Price (USD) | Importe / Amount (USD) |
        |---|---|---|---|---|---|---|
        | 1 | SYN-17 | Invented flange | 0000.00 | 100 | 12.50 | 1,250.00 |
        | | | | | | | Subtotal (USD) |
        | | | | | | | 1,250.00 |
        """;
    private const string French = """
        FACTURE N° SYN-99
        | Numéro de facture | SYN-99 | Conditions | Net 30 |
        | Date de facturation | 2026-01-20 | Devise | CAD |
        | Détail des articles facturés |
        | --- |
        | Code article | Description | Lot | Quantité | Unité | Prix unitaire | Montant |
        | SYN-40 2 | Profil fictif | LOT-23 | 200 | kg | 7,40 $ | 1 480,00 $ |
        | TRANSPORT | Frais de transport | - | 1 | forfait | 30,00 $ | 30,00 $ |
        | Sommaire des taxes et du total |
        | Sous-total | 1 510,00 $ |
        """;

    /// <summary>Check two recognized line formats and reject duplicate, mismatched or ambiguous business rows.</summary>
    internal static void Run()
    {
        foreach (var (text, part, qty, unit, amount, currency) in new[] {
            (Bilingual,"SYN-17","100",(string?)null,1250m,"USD"),(French,"SYN-40 2","200","kg",1480m,"CAD") })
        {
            var row = Project(text).Rows.Single(r => r.Kind == ObservationWire.Material);
            Check.Require(row.Label == part && row.Fields.Single(f => f.Field == CandidateFields.Quantity) is var q &&
                q.Literal == qty && q.Unit == unit && row.Fields.Single(f => f.Field == CandidateFields.ExtendedCost) is var a &&
                a.Unit == currency && decimal.Parse(a.Normalized!, System.Globalization.CultureInfo.InvariantCulture) == amount &&
                a.Evidence[0].Locator == row.Locator && a.Evidence[1].Locator.Line < row.Locator.Line,
                "Recover merchandise only, preserve the printed identifier, quantity unit and cited line amount.");
        }
        // C# raw strings preserve checkout line endings; normalize before mutating exact line boundaries.
        var bilingualLines = Bilingual.ReplaceLineEndings("\n");
        foreach (var invalid in new[] {
            Bilingual.Replace("1,250.00 |", "1,251.00 |"), French.Replace("1 480,00 $", "1 481,00 $"),
            French.Replace("Devise | CAD", "Devise | USD"), French.Replace("Frais de transport", "Deuxième article"),
            bilingualLines.Replace("FX-300\nConceptos", "FX-301\nConceptos"), Bilingual.Replace("Part No.", "Item"),
            French.Replace("Sommaire des taxes et du total", "Bloc inconnu"), bilingualLines.Replace("1,250.00 |\n| |", "1,250.00 |\n| 2 | SYN-18 | Another | 0000.00 | 1 | 1.00 | 1.00 |\n| |") })
            Check.Require(Project(invalid).Rows.All(r => r.Kind != ObservationWire.Material),
                "Do not guess a matching layout, currency, item boundary or amount.");
    }

    /// <summary>Build a single stored SPUR transcript fixture with explicit document and page coordinates.</summary>
    private static ObservationProjection Project(string text)
    {
        var id = Guid.NewGuid();
        return DocumentObservationParser.Project(id,JsonSerializer.Serialize(new { documentId=id, version=Wire.Version,
            readerVersion=Wire.SpurTablePrefix+"fixture", warnings=Array.Empty<string>(),fragments=new[] {
                new { method="ocr", locator=new {kind=Wire.Page,page=1}, text } } }),default);
    }
}
