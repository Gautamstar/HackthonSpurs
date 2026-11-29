namespace HackthonSpurs.Application.Queries;

public interface IDocumentInventoryReads
{
    /// <summary>Read summaries only, ordered by newest acceptance and then descending receipt ID.</summary>
    /// <param name="offset">Number of ordered receipts to skip.</param>
    /// <param name="before">Optional exclusive ordering key to continue without an offset.</param>
    /// <param name="limit">Maximum number of summaries to return.</param>
    /// <param name="ct">Request cancellation.</param>
    Task<DocumentInventoryPage> ListAsync(int offset, DocumentInventoryCursor? before, int limit, CancellationToken ct);
}
