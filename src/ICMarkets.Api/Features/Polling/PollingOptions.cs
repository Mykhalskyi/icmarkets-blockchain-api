using System.ComponentModel.DataAnnotations;
using ICMarkets.Api.Features.Polling;

namespace ICMarkets.Api.Features.Polling;

public sealed class PollingOptions
{
    public const string SectionName = "Polling";

    /// <summary>Turns the background collection on or off.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Pause after a successful request of a chain. The default of 7.5 minutes spreads BlockCypher's documented daily
    /// limit (1000 requests) over the five chains: 5 x 192 = 960 requests a day. 0 = poll as often as the request pacer
    /// (3 requests/second) allows, which uses up the hourly quota within a minute.
    /// </summary>
    [Range(0, 86_400_000)]
    public int MinDelayMilliseconds { get; set; } = 450_000;

    /// <summary>Pause after the first failed request of a chain; it doubles with each further failure.</summary>
    [Range(0.001, 86_400)]
    public double InitialBackoffSeconds { get; set; } = 1;

    /// <summary>Upper limit of the pause after failures.</summary>
    [Range(0.01, 1_440)]
    public double MaxBackoffMinutes { get; set; } = 60;

    public PollingPolicy ToPolicy() => new(
        TimeSpan.FromMilliseconds(MinDelayMilliseconds),
        TimeSpan.FromSeconds(InitialBackoffSeconds),
        TimeSpan.FromMinutes(MaxBackoffMinutes));
}
