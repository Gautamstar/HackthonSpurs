using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Tests;

/// <summary>Record requested native anchors and supply only navigation DTOs to application-only tests.</summary>
internal sealed class TrackerObservationFixture(Func<TrackerObservationBatch, IReadOnlyList<TrackerObservationMatch>> read)
    : ITrackerObservationReads
{
    internal static TrackerObservationFixture None { get; } = new(_ => []);
    internal int Calls { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<TrackerObservationMatch>> MatchAsync(TrackerObservationBatch batch, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(read(batch));
    }
}
