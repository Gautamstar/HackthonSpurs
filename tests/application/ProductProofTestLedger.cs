using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Simulate only product appends and replay; SQL constraints are covered by disposable end-to-end tests.</summary>
internal sealed class ProductProofTestLedger : IProductLineReads, IProductLineWriter, IProofCaseAvailability
{
    /// <inheritdoc />
    public Task<bool> SwitchedAsync(CancellationToken ct) => Task.FromResult(true);

    /// <inheritdoc />
    public Task<IReadOnlyList<ProofCaseAuditEvent>> RecentAsync(Guid lineId, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProofCaseAuditEvent>>([]);
    /// <inheritdoc />
    public Task LockPartAsync(string partId, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool> UniquePartAsync(string partId, CancellationToken ct) => Task.FromResult(
        lines.Count(row => string.Equals(row.Value.Identity.PartId, partId, StringComparison.OrdinalIgnoreCase)) == 1);

    private readonly List<ProductStored<ProductLine>> lines = [];
    private readonly Dictionary<(Guid, Guid), ProductStored<ProductLink>> links = [];
    private readonly Dictionary<(Guid, Guid), ProductStored<ProductRelianceDecision>> decisions = [];
    private readonly HashSet<(Guid, string)> digests = [];

    internal Dictionary<Guid, string> ReceiptHashes { get; } = [];

    /// <summary>Hydrate an existing exact line with the same scope shape as the real storage adapter in a projection-only fixture.</summary>
    internal ProductLine ScopeForReadFixture(ProductLine line, ProductScopeBinding scope)
    {
        var index = lines.FindIndex(item => item.Value.Id == line.Id);
        var hydrated = line with { Scope = scope };
        lines[index] = lines[index] with { Value = hydrated };
        return hydrated;
    }

    /// <summary>Model the committed child event without pretending the in-memory adapter verifies PostgreSQL writes.</summary>
    internal void AppendRenewalForReadFixture(Guid line, ProductLink child) =>
        links.Add((line, child.OperationId), new(child, string.Empty));


    /// <inheritdoc />
    public async Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct)
    {
        ReadingSnapshot = true;
        try { return await read(ct); }
        finally { ReadingSnapshot = false; }
    }

    internal bool ReadingSnapshot { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductLine>> ListAsync(int offset, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProductLine>>(lines.Skip(offset).Take(limit).Select(row => row.Value).ToArray());

    /// <inheritdoc />
    public Task<ProductLine?> GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(lines.SingleOrDefault(row => row.Value.Id == id)?.Value);

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductLine>> ForBomAsync(string productKey, Guid bomReceiptId,
        IReadOnlyList<string> lineIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProductLine>>(lines.Select(row => row.Value).Where(line =>
            line.Source?.DocumentId == bomReceiptId && line.Identity.ProductId == productKey &&
            lineIds.Contains(line.Identity.LineId, StringComparer.Ordinal)).ToArray());

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductLink>> LinksAsync(Guid id, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProductLink>>(links.Where(row => row.Key.Item1 == id).Select(row => row.Value.Value).ToArray());

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductRelianceDecision>> DecisionsAsync(Guid id, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProductRelianceDecision>>(decisions.Where(row => row.Key.Item1 == id)
            .Select(row => row.Value.Value).GroupBy(row => row.Field)
            .SelectMany(group => group.OrderByDescending(row => row.Version).Take(Policy.RecentProductDecisions)).ToArray());

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductRelianceDecision>> HistoryAsync(Guid id, string field, int after, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProductRelianceDecision>>(decisions.Where(row => row.Key.Item1 == id)
            .Select(row => row.Value.Value).Where(row => row.Field == field && row.Version > after)
            .OrderBy(row => row.Version).Take(limit).ToArray());

    /// <inheritdoc />
    public Task<string?> ReceiptHashAsync(Guid documentId, CancellationToken ct) =>
        Task.FromResult(ReceiptHashes.GetValueOrDefault(documentId));

    /// <inheritdoc />
    public Task<ReviewResult<T>> InTransactionAsync<T>(Func<CancellationToken, Task<ReviewResult<T>>> command,
        CancellationToken ct) where T : class => command(ct);

    /// <inheritdoc />
    public async Task<bool> LockLineAsync(Guid id, CancellationToken ct) => await GetAsync(id, ct) is not null;

    /// <inheritdoc />
    public Task LockReceiptsAsync(IEnumerable<Guid> documentIds, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<ProductStored<ProductLine>?> FindCreateAsync(Guid operationId, CancellationToken ct) =>
        Task.FromResult(lines.SingleOrDefault(row => row.Value.OperationId == operationId));

    /// <inheritdoc />
    public Task<bool> InsertLineAsync(ProductLine line, string fingerprint, CancellationToken ct)
    {
        if (lines.Any(row => row.Value.Identity.ProductId == line.Identity.ProductId && row.Value.Identity.LineId == line.Identity.LineId))
            return Task.FromResult(false);
        lines.Add(new(line, fingerprint));
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<ProductStored<ProductLink>?> FindLinkAsync(Guid id, Guid operationId, CancellationToken ct) =>
        Task.FromResult(links.GetValueOrDefault((id, operationId)));

    /// <inheritdoc />
    public Task<bool> InsertLinkAsync(Guid id, ProductLink link, string sourceHash, string rowKey, string fingerprint, CancellationToken ct)
    {
        if (!digests.Add((id, sourceHash))) return Task.FromResult(false);
        links.Add((id, link.OperationId), new(link, fingerprint));
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<ProductStored<ProductRelianceDecision>?> FindDecisionAsync(Guid id, Guid operationId, CancellationToken ct) =>
        Task.FromResult(decisions.GetValueOrDefault((id, operationId)));

    /// <inheritdoc />
    public Task AppendDecisionAsync(Guid id, ProductRelianceDecision decision, string fingerprint, CancellationToken ct)
    {
        decisions.Add((id, decision.OperationId), new(decision, fingerprint));
        return Task.CompletedTask;
    }
}
