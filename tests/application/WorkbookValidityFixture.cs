using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ApplicabilityOriginFixtures;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Run real review, comparison and tracker entry points over a native workbook with physically distinct rows.</summary>
internal sealed class WorkbookValidityFixture
{
    internal readonly Guid BomId = Guid.NewGuid();
    internal readonly Guid Certificate = Guid.NewGuid();
    internal readonly ProductProofPublications Publications = new();
    internal readonly ProductProofTestLedger Ledger = new();
    internal readonly WorkbookValidityClock Clock = new();
    internal readonly ReviewSources Sources;
    internal readonly ProductReviewRows Rows;
    internal readonly ProductLineQueries Proof;
    internal readonly NativeBomProjection Native;
    internal const string Closed = "2099-12-31";
    internal const string StartHeading = "Valid From";

    /// <summary>Bind exact invented published documents and the mutable controlled UTC clock to the real use cases.</summary>
    internal WorkbookValidityFixture()
    {
        Ledger.ReceiptHashes.Add(BomId, BomId.ToString());
        Ledger.ReceiptHashes.Add(Certificate, Certificate.ToString());
        Sources = new(new ExtractEvidenceCandidates(Publications));
        Rows = new(Sources, Publications);
        Proof = new(Ledger, Rows, Clock);
        Native = new(Publications);
    }

    /// <summary>Supply declaration data in the exact selected row; separate lots in nearby rows and sheets provide negative controls.</summary>
    internal static string DeclarationBook(Guid id, object? start, string end = Closed, string label = StartHeading,
        bool duplicate = false, string type = "Supplier Declaration")
    {
        IReadOnlyList<object?>[] rows =
        [
            ["Product", "Revision", "Line", "Part", "Country of Origin", "Document Type", label, "Valid To",
             "Supplier", "Supplier ID", "Lot", duplicate ? StartHeading : null],
            [Product, Revision, 10, "SYN-ARCH-PART", "China", type, start, end,
             "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT", duplicate ? new DateOnly(2099, 1, 1) : null],
            [Product, Revision, 10, "SYN-ARCH-PART", "China", "Supplier Declaration", new DateOnly(2098, 1, 1), Closed,
             "Fictive Metals", "SYN-ARCH-SUP", "NEIGHBOR-LOT"]
        ];
        IReadOnlyList<object?>[] other =
        [
            ["Product", "Revision", "Line", "Part", "Country of Origin", "Document Type", StartHeading, "Valid To",
             "Supplier", "Supplier ID", "Lot"],
            [Product, Revision, 10, "SYN-ARCH-PART", "China", "Supplier Declaration", new DateOnly(2098, 1, 1), Closed,
             "Fictive Metals", "SYN-ARCH-SUP", "OTHER-SHEET-LOT"]
        ];
        IReadOnlyList<object?>[] released =
        [
            ["SYN-OTHER Invented rotor - Engineering BOM"], ["Drawing SYN-OTHER Rev R5 | Status: Released"],
            ["Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD", "Ext cost CAD", "Supplier", "Supplier ID", "Lot"],
            [10, "UNRELATED", "Invented line", 1, "EA", 25, 25, "Fictive Metals", "SYN-OTHER-SUP", "SYN-OTHER-LOT"],
            ["Costs in CAD per unit"]
        ];
        return Workbooks(id, (CertificateSheet, rows), ("Another declaration", other), ("SYN-OTHER", released));
    }

    /// <summary>Read the exact bounded published review list, independently of its later approvals.</summary>
    internal async Task<IReadOnlyList<ReviewSummary>> ClaimsAsync(Guid id)
    {
        CandidateReviewQueries queries = new(Sources, Publications);
        List<ReviewSummary> items = [];
        for (int? offset = 0; offset is { } start;)
        {
            var list = (await queries.ListAsync(id, start, Policy.MaxReviewPage, default)).Value!;
            items.AddRange(list.Items);
            offset = list.NextOffset;
        }
        return items;
    }

    /// <summary>Record exact independent row pins. Omit the start unless its independently listed original is explicitly reviewed.</summary>
    internal async Task<ProductLineDetail> LinkAsync(object? start, string end = Closed, bool includeStart = false,
        bool duplicate = false, string type = "Supplier Declaration", string? correctedStart = null)
    {
        var baseline = await Publications.ApproveAsync(BomId, Bom(BomId, null));
        var create = await new CreateProductLine(Rows, Ledger, Clock).ExecuteAsync(new(Guid.NewGuid(),
            "Establish the exact invented baseline.", null, null, baseline), Actor, default);
        var line = create.Value!;
        Publications.Publications.Add(Certificate, DeclarationBook(Certificate, start, end, duplicate: duplicate, type: type));
        var selected = (await ClaimsAsync(Certificate)).Where(item => AtSource(item) &&
            item.Source.Status == CandidateLexicon.Candidate &&
            (item.Source.Field != CandidateFields.ValidFrom || includeStart)).ToArray();
        foreach (var claim in selected)
            Publications.Review(Certificate, claim.AssertionId,
                claim.Source.Field == CandidateFields.ValidFrom && correctedStart is not null ? ReviewLexicon.Correct : ReviewLexicon.Accept,
                claim.Source.Field == CandidateFields.ValidFrom ? correctedStart : null);
        var result = await new LinkProductSource(Ledger, Rows, Proof, Ledger, Clock).ExecuteAsync(line.Id,
            new(Guid.NewGuid(), "Record the reviewed invented source row, not an approval of every date.",
                new(Certificate, selected.Select(item => new ProductAssertionRef(item.AssertionId, 1)).ToArray())), Actor, default);
        return result.Value ?? throw new InvalidOperationException("Synthetic association not recorded: " + result.Error);
    }

    /// <summary>Find the appended start at the selected exact documentary row.</summary>
    internal async Task<ReviewSummary> StartAsync() => (await ClaimsAsync(Certificate))
        .Single(item => AtSource(item) && item.Source.Field == CandidateFields.ValidFrom);

    /// <summary>Read the selected tracker, preserving the original denominator whether or not proof is current.</summary>
    internal async Task ExpectAsync(bool covered, string? reason = null)
    {
        var tracker = new PrivateValueTrackerQueries(Native, Ledger, Proof, Clock, TrackerObservationFixture.None);
        var read = (await tracker.ReadAsync(new(Product, Revision, BomId, null), default)).Value!;
        var row = read.Lines.Single();
        Check.Require(read.TotalValue == 25 && read.EvidenceCoveragePercent == (covered ? 100 : 0) &&
            row.OriginCountry == (covered ? "CN" : null) && (reason is null || row.OriginIssue == reason),
            $"Expected 25 CAD, covered={covered}, reason={reason}; actual {read.EvidenceCoveragePercent}%, {row.OriginCountry}, {row.OriginIssue}.");
    }

    /// <summary>Identify the reference physically instead of borrowing another row's same part number.</summary>
    private static bool AtSource(ReviewSummary item) => item.WorkbookRow is { Sheet: CertificateSheet, Row: 2 };
}
