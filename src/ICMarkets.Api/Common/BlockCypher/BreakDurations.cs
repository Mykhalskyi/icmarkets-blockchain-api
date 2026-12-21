
namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>
/// How long the circuit stays open. The circuit opens because the quota is used up, so the break is never longer than
/// the time until the hourly quota resets. Within that limit: first <c>initial</c>, then twice as long after every
/// failed probe, up to <c>maximum</c>. This is the only part of the resilience setup that remembers something.
/// </summary>
internal sealed class BreakDurations(TimeSpan initial, TimeSpan maximum, TimeProvider time)
{
    private int _opened;   // consecutive openings without a successful close

    public TimeSpan Next()
    {
        var doublings = Math.Min(Interlocked.Increment(ref _opened) - 1, 30);
        var doubled = TimeSpan.FromTicks(Math.Min(initial.Ticks * (1L << doublings), maximum.Ticks));
        var untilReset = QuotaWindow.UntilHourlyReset(time.GetUtcNow());
        return doubled < untilReset ? doubled : untilReset;
    }

    public void Reset() => Interlocked.Exchange(ref _opened, 0);
}
