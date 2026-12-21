namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>BlockCypher's hourly request counter resets at the top of every hour (UTC).</summary>
public static class QuotaWindow
{
    private static readonly TimeSpan ResetMargin = TimeSpan.FromSeconds(5);

    /// <summary>Time until the next full hour, plus a small safety margin.</summary>
    public static TimeSpan UntilHourlyReset(DateTimeOffset nowUtc) =>
        TimeSpan.FromHours(1) - TimeSpan.FromTicks(nowUtc.UtcTicks % TimeSpan.TicksPerHour) + ResetMargin;
}
