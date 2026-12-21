using ICMarkets.Api.Common.BlockCypher;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Polly.CircuitBreaker;

namespace ICMarkets.UnitTests;

/// <summary>The Polly circuit breaker configuration, driven by a fake clock (no real waiting).</summary>
public class BlockCypherResilienceTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 16, 10, 20, 0, TimeSpan.Zero));

    private BlockCypherResilience Create(double initialSeconds = 10, double maxMinutes = 60) =>
        new(new CircuitBreakerOptions { FailureRatio = 0.5, MinimumThroughput = 3, InitialBreakSeconds = initialSeconds, MaxBreakMinutes = maxMinutes },
            maxRetries: 0, retryBaseDelay: TimeSpan.Zero, _time, NullLogger<BlockCypherResilience>.Instance);

    private static async Task<Exception?> Run(BlockCypherResilience r, Exception? failure = null)
    {
        try
        {
            await r.Breaker.ExecuteAsync(_ => failure is null ? ValueTask.FromResult(1) : throw failure, CancellationToken.None);
            return null;
        }
        catch (Exception ex) { return ex; }
    }

    /// <summary>The only failure that counts for the circuit breaker.</summary>
    private static Task<Exception?> Fail(BlockCypherResilience r) => Run(r, new BlockCypherRateLimitedException());

    private static async Task Trip(BlockCypherResilience r)
    {
        for (var i = 0; i < 3; i++) await Fail(r);
    }

    [Fact]
    public async Task Starts_closed_and_lets_requests_through()
    {
        var r = Create();

        Assert.Equal(CircuitState.Closed, r.State);
        Assert.Null(await Run(r));
    }

    [Fact]
    public async Task Opens_when_the_rate_limit_ratio_is_reached_within_the_sampling_window()
    {
        var r = Create();

        await Fail(r);
        await Fail(r);
        Assert.Equal(CircuitState.Closed, r.State);   // below the minimum throughput

        await Fail(r);

        Assert.Equal(CircuitState.Open, r.State);
        var rejected = Assert.IsType<BrokenCircuitException>(await Run(r));
        Assert.Equal(TimeSpan.FromSeconds(10), rejected.RetryAfter);
    }

    [Fact]
    public async Task Temporary_server_errors_never_open_the_circuit()
    {
        var r = Create();   // a sick chain must not block the healthy ones: these are the retry pipeline's business

        for (var i = 0; i < 10; i++) await Run(r, new TransientUpstreamException("HTTP 503"));

        Assert.Equal(CircuitState.Closed, r.State);
    }

    [Fact]
    public async Task Errors_the_breaker_does_not_handle_never_open_it()
    {
        var r = Create();

        for (var i = 0; i < 10; i++) await Run(r, new BlockCypherException("HTTP 404"));

        Assert.Equal(CircuitState.Closed, r.State);
    }

    [Fact]
    public async Task Successes_keep_the_failure_ratio_below_the_threshold()
    {
        var r = Create();

        await Run(r); await Run(r); await Run(r);
        await Fail(r);

        Assert.Equal(CircuitState.Closed, r.State);   // 1 of 4 failed
    }

    [Fact]
    public async Task Failures_older_than_the_sampling_window_are_forgotten()
    {
        var r = Create();
        await Fail(r); await Fail(r);

        _time.Advance(TimeSpan.FromSeconds(31));
        await Fail(r);

        Assert.Equal(CircuitState.Closed, r.State);
    }

    [Fact]
    public async Task Requests_are_rejected_while_open_and_the_remaining_time_shrinks()
    {
        var r = Create();
        await Trip(r);

        _time.Advance(TimeSpan.FromSeconds(4));

        var rejected = Assert.IsType<BrokenCircuitException>(await Run(r));
        Assert.Equal(TimeSpan.FromSeconds(6), rejected.RetryAfter);
    }

    [Fact]
    public async Task A_successful_probe_closes_the_circuit()
    {
        var r = Create();
        await Trip(r);
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Null(await Run(r));   // the probe

        Assert.Equal(CircuitState.Closed, r.State);
        Assert.Null(await Run(r));
    }

    [Fact]
    public async Task After_the_break_only_one_probe_is_allowed_at_a_time()
    {
        var r = Create();
        await Trip(r);
        _time.Advance(TimeSpan.FromSeconds(10));
        var release = new TaskCompletionSource();

        var probe = r.Breaker.ExecuteAsync(async _ => { await release.Task; return 1; }, CancellationToken.None).AsTask();
        var second = await Run(r);

        Assert.IsType<BrokenCircuitException>(second);
        release.SetResult();
        await probe;
        Assert.Equal(CircuitState.Closed, r.State);
    }

    [Fact]
    public async Task Every_failed_probe_doubles_the_break_and_a_close_resets_it()
    {
        var r = Create(initialSeconds: 10);
        var breaks = new List<double>();

        await Trip(r);
        for (var i = 0; i < 3; i++)
        {
            var rejected = Assert.IsType<BrokenCircuitException>(await Run(r));
            breaks.Add(rejected.RetryAfter!.Value.TotalSeconds);
            _time.Advance(rejected.RetryAfter.Value);
            await Fail(r);   // the probe fails
            Assert.Equal(CircuitState.Open, r.State);
        }
        Assert.Equal([10d, 20, 40], breaks);

        _time.Advance(TimeSpan.FromSeconds(80));   // the break after the third failed probe
        Assert.Null(await Run(r));   // successful probe -> closed, break length reset
        await Trip(r);

        Assert.Equal(TimeSpan.FromSeconds(10), Assert.IsType<BrokenCircuitException>(await Run(r)).RetryAfter);
    }

    [Fact]
    public async Task The_break_never_exceeds_the_maximum()
    {
        var r = Create(initialSeconds: 60, maxMinutes: 2);
        await Trip(r);

        for (var i = 0; i < 5; i++)
        {
            _time.Advance(TimeSpan.FromHours(1));
            await Fail(r);
        }

        Assert.Equal(TimeSpan.FromMinutes(2), Assert.IsType<BrokenCircuitException>(await Run(r)).RetryAfter);
    }

    [Fact]
    public async Task After_rate_limiting_the_break_ends_at_the_hourly_quota_reset()
    {
        var r = Create(initialSeconds: 3600);   // 10:20:00 now: the hourly counter resets at 11:00:00 (+5 s margin)

        await Trip(r);

        var wait = Assert.IsType<BrokenCircuitException>(await Run(r)).RetryAfter!.Value;
        Assert.Equal(TimeSpan.FromMinutes(40) + TimeSpan.FromSeconds(5), wait);
    }
}
