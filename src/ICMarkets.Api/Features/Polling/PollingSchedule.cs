using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Common.Chains;

namespace ICMarkets.Api.Features.Polling;

/// <param name="MinDelay">Pause after a successful request of a chain (zero = request again at once).</param>
/// <param name="InitialBackoff">Pause after the first failed request; it doubles with every further failure.</param>
/// <param name="MaxBackoff">Upper limit of the pause after failures.</param>
public sealed record PollingPolicy(TimeSpan MinDelay, TimeSpan InitialBackoff, TimeSpan MaxBackoff);

/// <summary>
/// Decides when each chain is requested next. Chains are polled as often as the policy allows;
/// every failed request doubles that chain's pause (1 s, 2 s, 4 s, ...) up to <see cref="PollingPolicy.MaxBackoff"/>,
/// and the first success resets it. Chains back off independently, so one flaky chain does not slow the others.
/// </summary>
/// <remarks>
/// An open circuit is not the chain's own failure: the breaker says when requests are allowed again
/// (<see cref="ChainFetchOutcome.RetryAfter"/>) and the chain simply waits for that. HTTP 429 is a failure like any other,
/// except that its pause never extends past the next full hour, when BlockCypher's hourly counter resets.
/// </remarks>
public sealed class PollingSchedule
{
    private readonly PollingPolicy _policy;
    private readonly IReadOnlyList<ChainDefinition> _chains;
    private readonly Dictionary<string, ChainState> _states;

    public PollingSchedule(PollingPolicy policy, IEnumerable<ChainDefinition> chains, DateTimeOffset now)
    {
        _policy = policy;
        _chains = chains.ToList();
        _states = _chains.ToDictionary(chain => chain.Key, _ => new ChainState(now));
    }

    public IReadOnlyList<ChainDefinition> GetDue(DateTimeOffset now) =>
        _chains.Where(chain => _states[chain.Key].NextDue <= now).ToList();

    public TimeSpan TimeUntilNextDue(DateTimeOffset now)
    {
        var wait = _states.Values.Min(state => state.NextDue) - now;
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    public int FailuresOf(string chainKey) => _states[chainKey].Failures;

    public DateTimeOffset NextDueOf(string chainKey) => _states[chainKey].NextDue;

    /// <summary>Records the outcomes of a fetch and schedules the next request of every chain involved.</summary>
    public void Apply(IEnumerable<ChainFetchOutcome> outcomes, DateTimeOffset now)
    {
        foreach (var outcome in outcomes)
            Apply(outcome, _states[outcome.ChainKey], now);
    }

    private void Apply(ChainFetchOutcome outcome, ChainState state, DateTimeOffset now)
    {
        switch (outcome.Status)
        {
            case FetchStatus.Stored:
            case FetchStatus.Unchanged:
                state.Failures = 0;
                state.NextDue = now + _policy.MinDelay;
                break;

            case FetchStatus.CircuitOpen:
                var wait = outcome.RetryAfter ?? TimeSpan.Zero;
                state.NextDue = now + (wait > _policy.MinDelay ? wait : _policy.MinDelay);
                break;

            default:
                state.Failures++;
                state.NextDue = now + BackoffAfter(state.Failures, now, capAtQuotaReset: outcome.Status == FetchStatus.RateLimited);
                break;
        }
    }

    /// <summary>The pause after the given number of consecutive failures (1 = the first failure).</summary>
    private TimeSpan BackoffAfter(int failures, DateTimeOffset now, bool capAtQuotaReset)
    {
        var doubled = _policy.InitialBackoff.Ticks * Math.Pow(2, Math.Min(failures - 1, 40));
        var pause = TimeSpan.FromTicks((long)Math.Min(doubled, _policy.MaxBackoff.Ticks));
        if (pause < _policy.MinDelay)
            pause = _policy.MinDelay;

        if (capAtQuotaReset)
        {
            var untilReset = QuotaWindow.UntilHourlyReset(now);
            if (untilReset < pause)
                pause = untilReset;
        }

        return pause;
    }

    private sealed class ChainState(DateTimeOffset nextDue)
    {
        public int Failures { get; set; }
        public DateTimeOffset NextDue { get; set; } = nextDue;
    }
}
