namespace HackthonSpurs.Application.Queries;

/// <summary>Look up the immutable admission metadata for one private receipt without loading its reading.</summary>
public interface IOriginalMetadataReads
{
    /// <summary>Return the expected digest, length and MIME type for id, or null if not admitted; ct cancels I/O.</summary>
    Task<OriginalMetadata?> FindAsync(Guid id, CancellationToken ct);
}
