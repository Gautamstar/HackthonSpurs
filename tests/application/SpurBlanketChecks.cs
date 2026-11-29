using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise the table-shaped SPUR publication without committing source documents or provider responses.</summary>
internal static class SpurBlanketChecks
{
    private const string Name = "Amaranth Components Ltd.";
    private const string Role = "| Certifier Role | Exporter and Producer | Importer | Other Co. |";
    private const string Start = "| Blanket Period From | 2032-01-01 | Exporter | Amaranth Components Ltd., Example |";
    private const string Goods = "| Part No. | Description of Good(s) | HS Tariff Classification | Origin Criterion | Country of Origin |";
    private const string Row = "| SYN-71 | Synthetic part | 8483.30 | B | Mexico |";

    /// <summary>Check append-only cited candidates and abstention on contradictory, unscoped or incomplete synthetic forms.</summary>
    internal static async Task<string> VerifyProjectionAsync(Guid id)
    {
        var text = string.Join('\n', CandidateLexicon.BlanketDesignation,
            "| Certification Type | Blanket Certification of Origin | Certifier Title | Director |", Start,
            "| Blanket Period To | 2032-12-31 | Producer | Amaranth Components", "", "", "Ltd., Example |", Role,
            CandidateLexicon.BlanketIssuerStart, "- Company: " + Name, CandidateLexicon.BlanketIssuerEnd + Name + ", Example)",
            CandidateLexicon.BlanketImporterStart, "- Company: Other Co.", "4. Blanket Period Covered From 2032-01-01 to 2032-12-31 inclusive.",
            CandidateLexicon.BlanketGoods, "", Goods, "|---|---|---|---|---|", Row);
        string Publish(string body) => CandidateChecks.OcrResult(id, body).Replace(Wire.SpurPrefix, Wire.SpurTablePrefix);
        var good = await CandidateChecks.ProjectAsync(id, Publish(text));
        var goods = good.Assertions.Take(3).ToArray();
        Check.Require(goods.Length == 3 && goods.All(a => a.RowContext is { Geometry: false }) &&
            good.Assertions.Skip(3).Select(a => a.Field).SequenceEqual(["documentType", "supplier", "validFrom", "validTo"]) &&
            good.Assertions.All(a => a.RowContext == goods[0].RowContext && a.Evidence.All(e => e.Locator.Page == 1 &&
                text.Contains(e.Excerpt, StringComparison.Ordinal))) && good.Assertions[4].RawValue == Name,
            "Append all four literal metadata fields to the same original SPUR goods row, preserving its existing assertions.");
        foreach (var broken in new[] { text.Replace(Role, Role + "\n" + Role), text.Replace(Role, Role.Replace("Exporter and Producer","Importer")),
            text.Replace(Start, Start.Replace(Name, "Another producer")), text.Replace("Ltd., Example |\n" + Role, "Holdings, Example |\n" + Role),
            text.Replace(Start, Start.Replace("2032-01-01","2031-01-01")), text.Replace(Goods, "Unrelated schedule\n" + Goods),
            text + "\n| Unparsed second row |", text + "\nDRAFT", text.Replace(CandidateLexicon.BlanketIssuerStart,"") })
        {
            var result = await CandidateChecks.ProjectAsync(id, Publish(broken));
            Check.Require(!result.Assertions.Any(a => a.Field is "supplier" or "documentType" or "validFrom" or "validTo"),
                "An ambiguous or incomplete form must not grant blanket certificate metadata.");
        }
        Check.Require(!(await CandidateChecks.ProjectAsync(id,CandidateChecks.OcrResult(id,text))).Assertions.Any(a => a.Field == "supplier"),
            "The legacy reader must not acquire structured blanket evidence.");
        return Publish(text);
    }
}
