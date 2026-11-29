using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Project an ordered receipt inventory directly from job metadata.</summary>
/// <param name="db">Scoped document database context.</param>
public sealed class PostgresDocumentInventoryReads(DocumentsDb db) : IDocumentInventoryReads
{
    /// <inheritdoc />
    public async Task<DocumentInventoryPage> ListAsync(int offset, DocumentInventoryCursor? before, int limit, CancellationToken ct)
    {
        var inventory = db.Documents.AsNoTracking();
        if (before is { } anchor)
            inventory = inventory.Where(row => EF.Functions.LessThan(ValueTuple.Create(row.CreatedAt, row.Id),
                ValueTuple.Create(anchor.CreatedAt, anchor.Id)));
        var ordered = inventory.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id);
        var rows = await (before is null && offset > 0 ? ordered.Skip(offset) : ordered)
            .Take(limit + 1)
            .Select(row => new { row.Id, row.State, row.MediaType, row.CreatedAt, row.SendToOcr })
            .ToListAsync(ct);
        int end = offset + limit;
        int? nextOffset = before is null && rows.Count > limit && end <= int.MaxValue - Policy.MaxDocumentInventoryPage
            ? end : null;
        DocumentInventoryCursor? next = rows.Count > limit ? new(rows[limit - 1].CreatedAt, rows[limit - 1].Id) : null;
        return new(rows.Take(limit).Select(row =>
            new DocumentInventoryItem(row.Id, row.State.ToString(), row.MediaType, row.CreatedAt, row.SendToOcr))
            .ToArray(), nextOffset, next);
    }
}
