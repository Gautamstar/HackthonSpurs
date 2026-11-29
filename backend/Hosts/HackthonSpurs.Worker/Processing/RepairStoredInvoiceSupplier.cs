using HackthonSpurs.Application.Processing;
using HackthonSpurs.Documents.Persistence.Processing;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HackthonSpurs.Worker.Processing;

/// <summary>Run one local maintenance command with only its private database connection, without starting any reader.</summary>
internal static class RepairStoredInvoiceSupplier
{
    /// <summary>Recompute the historical supplier for the exact receipt selected by args using the database configuration.</summary>
    internal static async Task<int> RunAsync(string[] args, IConfiguration configuration)
    {
        if (args.Length != 2 || !Guid.TryParseExact(args[1], "D", out var id) || id == Guid.Empty) return 2;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ObservationQueue.ProcessingSeconds));
        await using var db = NpgsqlDataSource.Create(DocumentConnections.Runtime(configuration));
        var repair = new PostgresInvoiceSupplierRepair(db);
        var source = await repair.SourceAsync(id, timeout.Token);
        if (source is null) return 3;
        var projection = DocumentObservationParser.Project(id, source.Value.Json, timeout.Token);
        return await repair.ApplyAsync(id, source.Value.Fingerprint, projection, timeout.Token) ? 0 : 3;
    }
}
