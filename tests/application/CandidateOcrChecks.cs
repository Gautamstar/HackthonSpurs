using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Tests;

internal static class CandidateOcrChecks
{
    /// <summary>Check labelled EN/FR values, abstention, independent pages and conflicting alternatives.</summary>
    internal static async Task RunAsync()
    {
        var id = Guid.NewGuid();
        var json = CandidateChecks.OcrResult(id,
            """
            FACTURE NO TX-19
            PART P7 LOT A1 SUP S1
            COÛT UNITAIRE : 12,50 CAD
            Quantité : 0,125 kg
            Country of origin: Canada
            Manufactured in: Mexique
            Origine : Inconnu
            Supplier: Former ACME
            HS: 7318.15; HS: 7326.90
            """,
            """
            Not the supplier: Fictional
            Example invoice number: FAKE-008
            Contact supplier: Fake Limited
            shipping origin: Canada
            Supplier address: Quebec, Canada
            Part of assembly
            Lot tracking
            Supplier onboarding
            Lot | Qty | Unit cost
            FFF-20 | 7 | CAD 12.50
            Origine :
            Canada
            Value: 40.00 EUR
            Unit cost: 1,234 CAD
            Unit cost: 1.234 EUR
            Unit cost 22.00
            Unit cost $11.50
            Country of origin: Canada/Mexico
            PART P9 LOT Z9; PART P8 LOT B2; HS 7308.90
            HS 8544.42
            """);
        var result = await CandidateChecks.ProjectAsync(id, json);
        var first = result.Assertions.Where(assertion => assertion.Evidence.Single().Locator.Page == 1).ToArray();
        Check.Require(first.Length == 12 && first[0] is { Field: "invoiceNumber", RawValue: "TX-19",
            NormalizedValue: "TX-19", Status: "candidate", Evidence: [var invoice] } &&
            invoice.Excerpt == "FACTURE NO TX-19" && invoice.CellSource is null && invoice.Locator.Sheet is null,
            "French invoice number and literal printed page must survive unchanged.");
        Assert(first, "partId", "P7", "P7", null);
        Assert(first, "lotId", "A1", "A1", null);
        Assert(first, "supplierId", "S1", "S1", null);
        Assert(first, "unitCost", "12,50 CAD", "12.50", "CAD");
        Assert(first, "quantity", "0,125 kg", "0.125", "kg");
        Assert(first, "declaredOrigin", "Canada", "CA", null);
        Assert(first, "manufacturingOrigin", "Mexique", "MX", null);
        Assert(first, "declaredOrigin", "Inconnu", null, null);
        Assert(first, "supplier", "Former ACME", null, null);
        Check.Require(first.Where(assertion => assertion.Field == "suggestedHs").Select(assertion => (assertion.RawValue, assertion.Status))
            .SequenceEqual([("7318.15", "conflict"), ("7326.90", "conflict")]), "Both same-line HS alternatives must survive.");

        var second = result.Assertions.Where(assertion => assertion.Evidence.Single().Locator.Page == 2).ToArray();
        Check.Require(second.Length == 11 && second.All(assertion => assertion.Evidence[0].Locator.Kind == "page"),
            "Prose, addresses, table cells, bare headers, generic value and other lines must not supply evidence.");
        foreach (var raw in new[] { "1,234 CAD", "1.234 EUR", "22.00", "$11.50" })
            Assert(second, "unitCost", raw, null, null);
        Assert(second, "declaredOrigin", "Canada/Mexico", null, null);
        Check.Require(second.Count(assertion => assertion.Status == "conflict" && assertion.Field is "partId" or "lotId") == 4,
            "Competing identities must not silently resolve or assign neighboring values.");
        Assert(second, "suggestedHs", "7308.90", null, null);
        Assert(second, "suggestedHs", "8544.42", "8544.42", null);

        var changed = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, "FACTURE NO OTHER-526"));
        Check.Require(changed.Assertions.Single().NormalizedValue == "OTHER-526", "Changing the stored input must change the candidate.");
    }

    /// <summary>Check the value, basis and complete status for one original assertion in the supplied scope.</summary>
    private static void Assert(CandidateAssertion[] assertions, string field, string raw, string? value, string? unit)
    {
        var claim = assertions.Single(assertion => assertion.Field == field && assertion.RawValue == raw);
        Check.Require(claim.NormalizedValue == value && claim.Unit == unit &&
            claim.Status == (value is null ? "unresolved" : "candidate"), $"Unexpected normalization for {field}: {raw}");
    }
}
