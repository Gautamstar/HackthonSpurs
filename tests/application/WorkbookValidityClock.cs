namespace HackthonSpurs.Application.Tests;

/// <summary>Use whole UTC dates, independent of the operator's browser locale or test machine’s system time.</summary>
internal sealed class WorkbookValidityClock : TimeProvider
{
    internal DateTimeOffset At { get; set; } = new(2031, 1, 2, 0, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => At;
}
