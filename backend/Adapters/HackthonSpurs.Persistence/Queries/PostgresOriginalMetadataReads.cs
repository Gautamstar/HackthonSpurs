using HackthonSpurs.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Read only immutable admission metadata from the private database.</summary>
public sealed class PostgresOriginalMetadataReads(DocumentsDb db) : IOriginalMetadataReads
{
    /// <inheritdoc />
    public Task<OriginalMetadata?> FindAsync(Guid id, CancellationToken ct) => db.Documents.AsNoTracking()
        .Where(d => d.Id == id).Select(d => new OriginalMetadata(d.Sha256, d.ByteCount, d.MediaType))
        .SingleOrDefaultAsync(ct);
}
