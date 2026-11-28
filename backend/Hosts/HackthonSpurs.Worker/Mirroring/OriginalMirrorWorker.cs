using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HackthonSpurs.Worker.Mirroring;

/// <summary>Deliver pending copies independently of admission and OCR.</summary>
/// <param name="mirror">Single-attempt application use case.</param>
/// <param name="logger">Safe diagnostics without provider details or credentials.</param>
internal sealed class OriginalMirrorWorker(ProcessOriginalMirror mirror,
    ILogger<OriginalMirrorWorker> logger) : BackgroundService
{
    /// <summary>Poll until stoppingToken requests shutdown; interrupted claims remain recoverable.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await mirror.RunOnceAsync(stoppingToken)) continue;
            }
            catch (NpgsqlException) { logger.LogWarning(ResourceText.MirrorQueueUnavailable); }
            catch (TimeoutException) { logger.LogWarning(ResourceText.MirrorQueueUnavailable); }
            await Task.Delay(TimeSpan.FromSeconds(Policy.MirrorPollSeconds), stoppingToken);
        }
    }
}
