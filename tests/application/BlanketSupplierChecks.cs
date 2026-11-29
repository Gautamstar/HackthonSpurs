using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Protect the bounded certificate template and the explicit origin-only supplier/part association.</summary>
internal static class BlanketSupplierChecks
{
    private const string Name = "Amaranth Components Ltd.";
    private const string Part = "SYN-71";
    private static readonly string[] Form = [CandidateLexicon.BlanketDesignation, CandidateLexicon.BlanketTypeLine,
        CandidateLexicon.BlanketRole, "Blanket Period From 2032-01-01", "Blanket Period To 2032-12-31",
        CandidateLexicon.BlanketIssuerStart, "+ Company: " + Name, CandidateLexicon.BlanketIssuerEnd + Name + ", Example place)",
        CandidateLexicon.BlanketImporterStart, "Company: Importer (never the issuer)",
        "4. Blanket Period Covered From 2032-01-01 to 2032-12-31 inclusive.", CandidateLexicon.BlanketGoods,
        "Part Country of Origin", Part + " Mexico"];

    /// <summary>Exercise publication and command APIs without privileged test access to implementation.</summary>
    internal static async Task RunAsync()
    {
        var id = Guid.NewGuid();
        var publication = Pdf(id, Form);
        var accepted = await CandidateChecks.ProjectAsync(id, publication);
        Check.Require(accepted.Assertions.Count == 6 && accepted.Assertions.All(a => a.RowContext is not null &&
            a.Evidence.All(e => Form.Any(l => l.Contains(e.Excerpt, StringComparison.Ordinal)))),
            "All certificate values must cite the original goods and issuer form.");
        foreach (var form in new[] { Form.Append("DRAFT"), Form.Append("Lot restricted"), Form.Append(CandidateLexicon.BlanketGoods),
            Form.Where(l => l != CandidateLexicon.BlanketRole), Form.Select(l => l.Replace("To 2032-12-31","To 2033-01-01")),
            Form.Select(l => l.Replace(CandidateLexicon.BlanketIssuerEnd + Name, CandidateLexicon.BlanketIssuerEnd + Name + "X")),
            Form.Select(l => l.Replace("+ Company:", "Unknown:")) })
            Check.Require((await CandidateChecks.ProjectAsync(id,Pdf(id,form))).Assertions.Count == 2,
                "Ambiguous issuer, coverage or scope must not project blanket proof.");
        var pubs = new ProductProofPublications();
        var ledger = new ProductProofTestLedger();
        var rows = new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(pubs)),pubs);
        var clock = new TestClock();
        var products = new ProductLineQueries(ledger,rows,clock);
        var link = new LinkProductSource(ledger,rows,products,ledger,clock);
        var create = new CreateProductLine(rows,ledger,clock);
        var bom = Guid.NewGuid();
        var baselineSource = await pubs.ApproveAsync(bom, Workbook(bom));
        ledger.ReceiptHashes[bom]=bom.ToString(); ledger.ReceiptHashes[id]=id.ToString();
        var baseline = (await create.ExecuteAsync(new(Guid.NewGuid(),"Reviewed synthetic workbook.",null,null,baselineSource),ProductProofPublications.Actor,default)).Value!;
        var source = await pubs.ApproveAsync(id,publication);
        Task<ReviewResult<ProductLineDetail>> Link(ProductSourceRef chosen) => link.ExecuteAsync(baseline.Id,
            new(Guid.NewGuid(),"Explicit exporter/producer scope.",chosen,ReviewedBlanketSupplier:true),ProductProofPublications.Actor,default);
        Check.Require((await Link(source)).Error is not null,"An unresolved issuer alias must not create a link.");
        var query = new CandidateReviewQueries(new ReviewSources(new ExtractEvidenceCandidates(pubs)),pubs);
        var issuer = (await query.ListAsync(id,0,50,default)).Value!.Items.Single(i => i.Source.Field == "supplier");
        pubs.Review(id,issuer.AssertionId,"correct","Amaranth");
        source = source with { Assertions=source.Assertions.Select(r => r.AssertionId == issuer.AssertionId ? r with { Version=2 } : r).ToArray() };
        Check.Require((await Link(source with { Assertions=source.Assertions.Skip(1).ToArray() })).Error is not null,
            "Skipped row evidence must not qualify a certificate.");
        var detail = (await Link(source)).Value!;
        Check.Require(detail.Links.Single().Active && detail.Comparisons.Single(c => c.Field == "declaredOrigin").Sources.Single().EligibleForReliance,
            "A current, reviewed, explicitly linked certificate qualifies only its covered declared origin.");
        clock.Now = clock.Now.AddDays(1);
        Check.Require(!(await products.DetailAsync(baseline.Id,default)).Value!.Links.Single().Active,
            "The day after inclusive expiry no certificate contribution may remain.");
    }

    /// <summary>Serialize an invented PDF reading with independently placed word boxes and the supplied literal form.</summary>
    private static string Pdf(Guid id, IEnumerable<string> form)
    {
        var coords = new[] { ("Covered",10,15),("Originating",55,15),("Goods",120,15),
            ("Part",10,40),("Country",170,40),("of",210,40),("Origin",225,40),
            (Part,10,65),("Mexico",170,65) };
        var words = coords.Select(w => new {text=w.Item1,x=w.Item2,y=w.Item3,width=w.Item1.Length*5,height=10});
        return JsonSerializer.Serialize(new {documentId=id,version="1",readerVersion=Wire.LocalPdfVersion,
            fragments=new[] {new {method="ocr",locator=new {kind="page",page=1},text=string.Join('\n',form),words}}});
    }

    /// <summary>Publish a synthetic table with independent literal BOM and supplier identity.</summary>
    private static string Workbook(Guid id)
    {
        string[][] table = [["Product","Line","Part","Supplier"],["SYN-100","10",Part,"Amaranth"]];
        var fragments = table.SelectMany((row,r) => row.Select((v,c) => new {method="native",text=v,
            locator=new {kind="cells",sheet="BOM",range=$"{(char)('A'+c)}{r+1}"},cell=new {kind="text",source="literal"}}));
        return JsonSerializer.Serialize(new { documentId=id, version="1", readerVersion=Wire.WorkbookVersion, fragments,
            workbook=new { sheets=new[]{ new {name="BOM",visibility="visible"} } } });
    }

    /// <summary>Set the current test instant at the inclusive endpoint.</summary>
    private sealed class TestClock : TimeProvider
    {
        internal DateTimeOffset Now {get;set;} = new(2032,12,31,12,0,0,TimeSpan.Zero);
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
