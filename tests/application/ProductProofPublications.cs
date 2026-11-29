using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Expose invented receipt transcripts and independently mutable candidate review heads.</summary>
internal sealed class ProductProofPublications : IDocumentReads, ICandidateReviewReads
{
    internal static readonly Guid Actor = Guid.NewGuid();
    internal static readonly DateTimeOffset Instant = new(2031, 1, 2, 6, 0, 0, TimeSpan.Zero);
    internal Dictionary<Guid, string> Publications { get; } = [];
    private readonly Dictionary<(Guid, string), ReviewDecision> heads = [];

    /// <summary>Return the operation reference after approving candidates except unreviewed, optionally selecting an explicit OCR row line.</summary>
    internal async Task<ProductSourceRef> ApproveAsync(Guid receipt, string publication, string? unreviewed = null,
        int? rowLine = null)
    {
        Publications.Add(receipt, publication);
        var source = new ReviewSources(new ExtractEvidenceCandidates(this));
        var query = new CandidateReviewQueries(source, this);
        var result = await query.ListAsync(receipt, 0, 50, default);
        var items = result.Value!.Items.Where(item => item.Source.Status == "candidate" && item.Source.Field != unreviewed).ToArray();
        foreach (var item in items) Review(receipt, item.AssertionId, "accept");
        return new(receipt, items.Where(item => item.WorkbookRow is not null ||
                item.Source.RowContext is { } row && (rowLine is null || row.RowLine == rowLine))
            .Select(item => new ProductAssertionRef(item.AssertionId, 1)).ToArray());
    }

    /// <summary>Set a new reviewed head for assertionId on receipt with the given action, optional revised value and optional decidedAt instant.</summary>
    internal void Review(Guid receipt, string assertionId, string action, string? value = null,
        DateTimeOffset? decidedAt = null)
    {
        var key = (receipt, assertionId);
        var version = (heads.GetValueOrDefault(key)?.Version ?? 0) + 1;
        heads[key] = new(version, Guid.NewGuid(), action, value, null, "Invented source checked.", Actor, decidedAt ?? Instant);
    }

    /// <summary>Build a native workbook publication with independent original cells in one fictitious BOM row.</summary>
    internal static string Workbook(Guid receipt)
    {
        string[][] rows = [["Product", "Line", "Part", "Lot", "Supplier ID", "Net mass", "Mass unit", "HS", "Manufacturing Origin"],
            ["PROD-1", "LINE-1", "PART-1", "LOT-1", "SUP-1", "0.125", "kg", "7318.15", "Canada"]];
        return JsonSerializer.Serialize(new
        {
            documentId = receipt, version = Wire.Version, readerVersion = Wire.WorkbookVersion,
            fragments = rows.SelectMany((row, index) => row.Select((cell, column) => new
            {
                method = "native", text = cell, locator = new { kind = "cells", sheet = "BOM", range = $"{(char)('A' + column)}{index + 1}" },
                cell = new { kind = "text", source = "literal" }
            })),
            workbook = new { sheets = new[] { new { name = "BOM", visibility = "visible" } } }
        });
    }

    /// <inheritdoc />
    public Task<DocumentResultView?> GetResultAsync(Guid id, CancellationToken ct) =>
        Task.FromResult<DocumentResultView?>(Publications.TryGetValue(id, out var json) ? new(ReadingAvailability.Published, json) : null);

    /// <inheritdoc />
    public Task<DocumentStatusView?> GetStatusAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<DocumentIndexStatusView?> GetIndexStatusAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, ReviewDecision>> GetLatestAsync(Guid documentId, IReadOnlyList<string> assertionIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, ReviewDecision>>(assertionIds.Where(id => heads.ContainsKey((documentId, id)))
            .ToDictionary(id => id, id => heads[(documentId, id)]));

    /// <inheritdoc />
    public Task<ReviewDetail?> GetSavedAsync(ReviewTarget target, int afterVersion, int limit, CancellationToken ct) =>
        throw new NotSupportedException();
}
