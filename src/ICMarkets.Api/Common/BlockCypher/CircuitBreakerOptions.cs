using System.ComponentModel.DataAnnotations;

namespace ICMarkets.Api.Common.BlockCypher;

public sealed class CircuitBreakerOptions
{
    public const string SectionName = "CircuitBreaker";

    /// <summary>Share of rate-limited requests within <see cref="SamplingDurationSeconds"/> that opens the circuit.</summary>
    [Range(0.01, 1.0)]
    public double FailureRatio { get; set; } = 0.5;

    /// <summary>Requests needed in the sampling window before the ratio is evaluated (Polly requires at least 2).</summary>
    [Range(2, 10_000)]
    public int MinimumThroughput { get; set; } = 3;

    [Range(1, 3_600)]
    public double SamplingDurationSeconds { get; set; } = 30;

    /// <summary>First open period; it doubles each time the probe request fails again.</summary>
    [Range(0.001, 86_400)]
    public double InitialBreakSeconds { get; set; } = 1;

    [Range(0.01, 1_440)]
    public double MaxBreakMinutes { get; set; } = 60;
}
