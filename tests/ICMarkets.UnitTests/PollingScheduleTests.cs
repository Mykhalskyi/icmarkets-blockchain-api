using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Features.Polling;
using ICMarkets.Api.Common.Chains;

namespace ICMarkets.UnitTests;

public class PollingScheduleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 10, 20, 0, TimeSpan.Zero);
    private static readonly PollingPolicy AsFastAsPossible =
        new(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(60));

    private static PollingSchedule Create(PollingPolicy? policy = null) =>
        new(policy ?? AsFastAsPossible, SupportedChains.All, T0);

    private static ChainFetchOutcome Outcome(string key, FetchStatus status) => new(key, status);

    private static void Fail(PollingSchedule s, string key, DateTimeOffset now, FetchStatus status = FetchStatus.Failed)
        => s.Apply([Outcome(key, status)], now);

    [Fact]
    public void Every_chain_is_due_at_the_start()
        => Assert.Equal(5, Create().GetDue(T0).Count);

    [Fact]
    public void Without_a_minimum_delay_a_successful_chain_is_due_again_immediately()
    {
        var schedule = Create();
        schedule.Apply(SupportedChains.All.Select(c => Outcome(c.Key, FetchStatus.Stored)), T0);

        Assert.Equal(5, schedule.GetDue(T0).Count);
        Assert.Equal(TimeSpan.Zero, schedule.TimeUntilNextDue(T0));
    }

    [Fact]
    public void A_minimum_delay_postpones_the_next_request_of_a_successful_chain()
    {
        var schedule = Create(AsFastAsPossible with { MinDelay = TimeSpan.FromSeconds(30) });
        schedule.Apply(SupportedChains.All.Select(c => Outcome(c.Key, FetchStatus.Stored)), T0);

        Assert.Empty(schedule.GetDue(T0.AddSeconds(29)));
        Assert.Equal(TimeSpan.FromSeconds(30), schedule.TimeUntilNextDue(T0));
        Assert.Equal(5, schedule.GetDue(T0.AddSeconds(30)).Count);
    }

    [Fact]
    public void An_unchanged_response_counts_as_a_success()
    {
        var schedule = Create(AsFastAsPossible with { MinDelay = TimeSpan.FromSeconds(30) });
        Fail(schedule, "btc/main", T0);   // one earlier failure

        schedule.Apply([Outcome("btc/main", FetchStatus.Unchanged)], T0.AddSeconds(1));

        Assert.Equal(0, schedule.FailuresOf("btc/main"));
        Assert.Equal(T0.AddSeconds(31), schedule.NextDueOf("btc/main"));
    }

    [Fact]
    public void Each_failure_doubles_the_pause()
    {
        var schedule = Create();
        var now = T0;
        var pauses = new List<double>();

        for (var i = 0; i < 6; i++)
        {
            Fail(schedule, "btc/main", now);
            pauses.Add((schedule.NextDueOf("btc/main") - now).TotalSeconds);
            now = schedule.NextDueOf("btc/main");
        }

        Assert.Equal([1d, 2, 4, 8, 16, 32], pauses);
        Assert.Equal(6, schedule.FailuresOf("btc/main"));
    }

    [Fact]
    public void The_pause_never_exceeds_the_maximum()
    {
        var schedule = Create(AsFastAsPossible with { MaxBackoff = TimeSpan.FromSeconds(10) });
        var now = T0;
        for (var i = 0; i < 12; i++) { Fail(schedule, "btc/main", now); now = schedule.NextDueOf("btc/main"); }

        Fail(schedule, "btc/main", now);
        Assert.Equal(TimeSpan.FromSeconds(10), schedule.NextDueOf("btc/main") - now);
    }

    [Fact]
    public void A_success_resets_the_pause()
    {
        var schedule = Create();
        Fail(schedule, "btc/main", T0);
        Fail(schedule, "btc/main", T0.AddSeconds(1));
        Assert.Equal(2, schedule.FailuresOf("btc/main"));

        schedule.Apply([Outcome("btc/main", FetchStatus.Stored)], T0.AddSeconds(3));
        Fail(schedule, "btc/main", T0.AddSeconds(3));

        Assert.Equal(1, schedule.FailuresOf("btc/main"));
        Assert.Equal(TimeSpan.FromSeconds(1), schedule.NextDueOf("btc/main") - T0.AddSeconds(3));
    }

    [Fact]
    public void A_failing_chain_does_not_slow_down_the_others()
    {
        var schedule = Create();
        schedule.Apply([
            Outcome("btc/test3", FetchStatus.Failed), Outcome("btc/main", FetchStatus.Stored),
            Outcome("eth/main", FetchStatus.Stored), Outcome("dash/main", FetchStatus.Stored),
            Outcome("ltc/main", FetchStatus.Stored)], T0);

        var due = schedule.GetDue(T0).Select(c => c.Key).Order().ToList();

        Assert.Equal(["btc/main", "dash/main", "eth/main", "ltc/main"], due);
        Assert.Equal(T0.AddSeconds(1), schedule.NextDueOf("btc/test3"));
    }

    [Fact]
    public void An_open_circuit_postpones_every_chain_until_the_breaker_lets_requests_through()
    {
        var schedule = Create();
        schedule.Apply(SupportedChains.All.Select(c =>
            new ChainFetchOutcome(c.Key, FetchStatus.CircuitOpen, null, TimeSpan.FromSeconds(30))), T0);

        Assert.Empty(schedule.GetDue(T0.AddSeconds(29)));
        Assert.Equal(5, schedule.GetDue(T0.AddSeconds(30)).Count);
        Assert.Equal(TimeSpan.FromSeconds(30), schedule.TimeUntilNextDue(T0));
        Assert.All(SupportedChains.All, c => Assert.Equal(0, schedule.FailuresOf(c.Key)));
    }

    [Fact]
    public void Rate_limiting_is_a_failure_of_the_chain_and_doubles_its_pause()
    {
        var schedule = Create();

        schedule.Apply([Outcome("eth/main", FetchStatus.RateLimited)], T0);
        schedule.Apply([Outcome("eth/main", FetchStatus.RateLimited)], T0.AddSeconds(1));

        Assert.Equal(2, schedule.FailuresOf("eth/main"));
        Assert.Equal(T0.AddSeconds(1).AddSeconds(2), schedule.NextDueOf("eth/main"));
    }

    [Fact]
    public void After_rate_limiting_the_wait_ends_at_the_hourly_reset_if_that_comes_first()
    {
        var schedule = Create(AsFastAsPossible with { InitialBackoff = TimeSpan.FromMinutes(30) });
        var now = new DateTimeOffset(2026, 12, 16, 10, 50, 0, TimeSpan.Zero);

        // 4 consecutive limits would mean 30 * 2^3 = 240 minutes, but the counter resets at 11:00
        for (var i = 0; i < 4; i++) schedule.Apply([Outcome("btc/main", FetchStatus.RateLimited)], now);   // no wait hint

        Assert.Equal(new DateTimeOffset(2026, 12, 16, 11, 0, 5, TimeSpan.Zero), schedule.NextDueOf("btc/main"));
    }

    [Fact]
    public void Ordinary_failures_are_not_capped_by_the_hourly_reset()
    {
        var schedule = Create(AsFastAsPossible with { InitialBackoff = TimeSpan.FromMinutes(30) });
        var now = new DateTimeOffset(2026, 12, 16, 10, 50, 0, TimeSpan.Zero);

        Fail(schedule, "btc/main", now);

        Assert.Equal(now.AddMinutes(30), schedule.NextDueOf("btc/main"));
    }

    [Fact]
    public void A_pause_is_never_shorter_than_the_minimum_delay()
    {
        var schedule = Create(AsFastAsPossible with { MinDelay = TimeSpan.FromSeconds(20) });

        Fail(schedule, "btc/main", T0);

        Assert.Equal(TimeSpan.FromSeconds(20), schedule.NextDueOf("btc/main") - T0);
    }
}
