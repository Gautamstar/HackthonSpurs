using HackthonSpurs.Application.Processing;
using HackthonSpurs.Documents.Persistence.Processing;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HackthonSpurs.Worker.Processing;

/// <summary>Run a receipt-scoped BOM refresh without starting any reader or opening an original.</summary>
internal static class RefreshStoredPrintedBom
{
    /// <summary>Project the stored reading for the requested receipt and report the additive maintenance outcome.</summary>
    public static async Task<int> RunAsync(string[] args, IConfiguration configuration)
    {
        if (args.Length != 2 || !Guid.TryParseExact(args[1], "D", out var id) || id == Guid.Empty) return 2;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ObservationQueue.ProcessingSeconds));
        await using var db = NpgsqlDataSource.Create(DocumentConnections.Runtime(configuration));
        var source = await new PostgresProjectionRefreshSource(db).SourceAsync(id, timeout.Token);
        if (source is null) return 3;
        var projected = DocumentObservationParser.Project(id, source.Value.Json, timeout.Token);
        var refresh = new PostgresPrintedBomRefresh(db);
        return await refresh.ApplyAsync(id, source.Value.Fingerprint, projected, timeout.Token) ? 0 : 3;
    }
}
