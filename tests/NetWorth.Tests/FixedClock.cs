namespace NetWorth.Tests;

/// <summary>A clock that stands still, so a test decides what "this month" is. Noon UTC, so the local offset stays in the same month.</summary>
internal sealed class FixedClock : TimeProvider
{
    private readonly DateTimeOffset _now;

    public FixedClock(int year, int month, int day) => _now = new DateTimeOffset(year, month, day, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
}
