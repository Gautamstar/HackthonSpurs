using HackthonSpurs.Application.Processing;
using HackthonSpurs.Documents.Persistence.Processing;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HackthonSpurs.Worker.Processing;

/// <summary>Explicit local maintenance command. Does not start a queue, open originals, or configure any provider.</summary>
internal static class RefreshStoredInvoice
{
    /// <summary>Derive one missing invoice material from the stored receipt selected by arguments and return a process exit code.</summary>
    public static async Task<int> RunAsync(string[] args, IConfiguration configuration)
    {
        if (args.Length != 2 || !Guid.TryParseExact(args[1], "D", out var id) || id == Guid.Empty) return 2;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ObservationQueue.ProcessingSeconds));
        await using var db = NpgsqlDataSource.Create(DocumentConnections.Runtime(configuration));
        var source = await new PostgresProjectionRefreshSource(db).SourceAsync(id, timeout.Token);
        if (source is null) return 3;
        var projected = DocumentObservationParser.Project(id, source.Value.Json, timeout.Token);
        var refresh = new PostgresInvoiceRefresh(db);
        return await refresh.ApplyAsync(id, source.Value.Fingerprint, projected, timeout.Token) ? 0 : 3;
    }
}
