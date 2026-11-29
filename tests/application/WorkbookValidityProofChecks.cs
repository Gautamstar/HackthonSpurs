using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ApplicabilityOriginFixtures;
using static HackthonSpurs.Application.Tests.ProductProofPublications;
using static HackthonSpurs.Application.Tests.WorkbookValidityFixture;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise source-specific inclusivity, compatible legacy histories and continued independent authorization.</summary>
internal static class WorkbookValidityProofChecks
{
    /// <summary>Run the read and command tests against honest raw date sources and deliberate review decisions.</summary>
    internal static async Task RunAsync()
    {
        await PrefixAsync();
        await FutureAsync();
        await WindowAsync();
        await WithdrawnAsync();
        await RejectInvalidAsync("02/03/2031");
        await RejectInvalidAsync(new DateOnly(2031, 1, 1), duplicate: true);
        await RejectInvalidAsync(new DateOnly(2099, 12, 31), end: "2099-12-30");
        await RejectInvalidAsync(new DateOnly(2098, 1, 1), correction: "2031-01-01", future: true);
        var absent = new WorkbookValidityFixture();
        await absent.LinkAsync(null);
        await absent.ExpectAsync(true);
    }

    /// <summary>Check all historical IDs and exact BOM-title evidence precede the new bounded native claim suffix.</summary>
    private static async Task PrefixAsync()
    {
        var f = new WorkbookValidityFixture();
        var doc = f.Certificate;
        f.Publications.Publications[doc] = DeclarationBook(doc, new DateOnly(2031, 1, 2), label: "Validity note");
        var previous = await f.ClaimsAsync(doc);
        f.Publications.Publications[doc] = DeclarationBook(doc, new DateOnly(2031, 1, 2));
        var current = await f.ClaimsAsync(doc);
        var prefix = previous.TakeWhile(item => item.Source.Field != CandidateFields.ValidFrom).ToArray();
        Check.Require(prefix.Any(item => item.WorkbookRow is { Sheet: "SYN-OTHER", Row: 4 } &&
            item.Source.Field == CandidateFields.ProductId && item.Source.Evidence[0].Locator.Range == "A1"),
            "The immutable prefix includes BOM-title product identity, not only the old row metadata.");
        Check.Require(prefix.Select(item => item.AssertionId).SequenceEqual(current.Take(prefix.Length).Select(item => item.AssertionId)),
            "All original workbook field and title assertion IDs and order remain unchanged.");
        var added = current.Skip(prefix.Length).ToArray();
        Check.Require(added.Length == 3 && added.All(item => item.Source.Field == CandidateFields.ValidFrom && item.Version == 0) &&
            added[0].WorkbookRow == new ProductSourceLocation(Sheet: CertificateSheet, HeaderRow: 1, FirstColumn: 1, Row: 2) &&
            added[0].Source.NormalizedValue == "2031-01-02" &&
            added[0].Source.Evidence.Select(item => item.Locator.Range).SequenceEqual(new[] { "G2", "G1" }),
            "Exact native Date cells are appended with their own row context, raw value, and heading; no implicit review.");
    }

    /// <summary>Keep a previously premature association uncredited after its UTC start; an explicit scoped renewal is available.</summary>
    private static async Task FutureAsync()
    {
        var f = new WorkbookValidityFixture();
        var initial = await f.LinkAsync(new DateOnly(2031, 1, 3));
        var link = initial.Links.Single();
        var start = await f.StartAsync();
        Check.Require(link.ValidFrom is null && start.Version == 0,
            "An original endpoint must never appear among approved dates without review.");
        await f.ExpectAsync(false, ProductWire.SourceNotCurrent);
        var comparison = initial.Comparisons.Single(item => item.Field == CandidateFields.DeclaredOrigin);
        var attempt = await new SaveProductReliance(f.Ledger, f.Proof, f.Ledger, f.Clock).ExecuteAsync(initial.Line.Id,
            new(Guid.NewGuid(), comparison.Field, comparison.Revision, 0, ProductWire.RelyOnSource,
                "Do not use a source outside its own validity.", comparison.Sources.Single().AssertionId), Actor, default);
        Check.Require(attempt.Error == Errors.ProductRelianceUnavailable,
            "An explicit current request cannot rely on a not-yet-valid documentary source.");
        f.Clock.At = f.Clock.At.AddDays(1);
        await f.ExpectAsync(false, ProductWire.SourceNotCurrent);

        var fixtures = new ApplicabilityOriginFixtures();
        var target = fixtures.Store(f.BomId, f.Publications.Publications[f.BomId], 4).Reference;
        var source = fixtures.Store(f.Certificate, f.Publications.Publications[f.Certificate], 2, CertificateSheet).Reference;
        var scoped = f.Ledger.ScopeForReadFixture(initial.Line, new(Guid.NewGuid(), f.BomId, target.ProjectionVersion,
            Product, Product, Revision, target.SourceFingerprint, target.RowKey, target.Locator, true));
        var cases = new ProofCaseQueries(fixtures, f.Publications, f.Ledger, f.Rows, f.Native, f.Proof, f.Ledger, new(true), f.Clock);
        var current = (await cases.ExecuteAsync(new(target.DocumentId, target.ProjectionVersion, target.RowKey),
            new(source.DocumentId, source.ProjectionVersion, source.RowKey), default)).Value!;
        Check.Require(current.AvailableActions.Contains(ProofCaseWire.Renew) && current.RenewableLinkId == link.Id,
            "A scoped exact case may explicitly renew the old association once the independent documentary period is current.");
        await f.ExpectAsync(false, ProductWire.SourceNotCurrent);
        f.Ledger.AppendRenewalForReadFixture(scoped.Id, link with
        {
            Id = Guid.NewGuid(), OperationId = Guid.NewGuid(), CreatedAt = f.Clock.At, RenewedFrom = link.Id
        });
        await f.ExpectAsync(true);
    }

    /// <summary>Allow authorization on each inclusive UTC endpoint without reading another lot or sheet.</summary>
    private static async Task WindowAsync()
    {
        var f = new WorkbookValidityFixture();
        var start = new DateOnly(2031, 1, 2);
        var detail = await f.LinkAsync(start, "2031-01-03");
        Check.Require(detail.Links.Single().ValidFrom is null, "Passing a veto is not approval of its raw date.");
        await f.ExpectAsync(true);
        f.Clock.At = f.Clock.At.AddDays(1);
        await f.ExpectAsync(true);
        f.Clock.At = f.Clock.At.AddDays(1);
        await f.ExpectAsync(false, ProductWire.SourceExpired);
        var certificate = new WorkbookValidityFixture();
        var proof = await certificate.LinkAsync(start, includeStart: true, type: "Certificate of Origin");
        Check.Require(proof.Links.Single().ValidFrom == "2031-01-02", "A native start is approved only after exact marked review.");
        await certificate.ExpectAsync(true);
    }

    /// <summary>Stop counting a source whose exact reviewed start is later rejected or changed, even when the literal agrees again.</summary>
    private static async Task WithdrawnAsync()
    {
        var f = new WorkbookValidityFixture();
        await f.LinkAsync(new DateOnly(2031, 1, 2), includeStart: true);
        var claim = await f.StartAsync();
        await f.ExpectAsync(true);
        f.Publications.Review(f.Certificate, claim.AssertionId, ReviewLexicon.Reject);
        await f.ExpectAsync(false, ApplicabilityWire.SourceVersionChanged);
        f.Publications.Review(f.Certificate, claim.AssertionId, ReviewLexicon.Accept);
        await f.ExpectAsync(false, ApplicabilityWire.SourceVersionChanged);
        var unpinned = new WorkbookValidityFixture();
        await unpinned.LinkAsync(new DateOnly(2031, 1, 2));
        await unpinned.ExpectAsync(true);
        var added = await unpinned.StartAsync();
        unpinned.Publications.Review(unpinned.Certificate, added.AssertionId, ReviewLexicon.Unresolved);
        await unpinned.ExpectAsync(false, ProductWire.OriginValidityUnconfirmed);
        unpinned.Publications.Review(unpinned.Certificate, added.AssertionId, ReviewLexicon.Accept);
        await unpinned.ExpectAsync(false, ApplicabilityWire.SourceVersionChanged);
    }

    /// <summary>Do not depend on an ambiguous, inverted or originally future interval even with a recorded link or correction.</summary>
    private static async Task RejectInvalidAsync(object start, string end = Closed, bool duplicate = false,
        string? correction = null, bool future = false)
    {
        var f = new WorkbookValidityFixture();
        await f.LinkAsync(start, end, includeStart: correction is not null, duplicate: duplicate, correctedStart: correction);
        await f.ExpectAsync(false, future ? ProductWire.SourceNotCurrent : ProductWire.MetadataConflict);
    }
}
