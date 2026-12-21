using ICMarkets.Api.Common.BlockCypher;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>
/// The Polly pipelines used for every BlockCypher request. Both are shared by all chains.
/// <list type="bullet">
/// <item><see cref="Retry"/> repeats temporary failures of a single request (5xx, timeouts, network errors) with an
/// exponential delay. This is a problem of one chain; it never affects the others.</item>
/// <item><see cref="Breaker"/> protects the quota, which all chains share: after HTTP 429 it stops every request for a
/// while, then lets one probe through (see <see cref="BreakDurations"/>). It reacts to 429 only, so a sick chain such as
/// the unreliable testnet cannot block the healthy ones.</item>
/// </list>
/// A request travels: retry → request pacer → circuit breaker → HTTP call.
/// </summary>
public sealed class BlockCypherResilience
{
    private readonly CircuitBreakerStateProvider _state = new();

    public BlockCypherResilience(
        CircuitBreakerOptions breaker, int maxRetries, TimeSpan retryBaseDelay, TimeProvider time, ILogger<BlockCypherResilience> logger)
    {
        Retry = BuildRetry(maxRetries, retryBaseDelay, time, logger);
        Breaker = BuildBreaker(breaker, time, logger);
    }

    /// <summary>Repeats the whole attempt (pacing and circuit breaker included) after temporary failures.</summary>
    public ResiliencePipeline Retry { get; }

    /// <summary>Rejects calls with <see cref="BrokenCircuitException"/> while the circuit is open.</summary>
    public ResiliencePipeline Breaker { get; }

    public CircuitState State => _state.CircuitState;

    private static ResiliencePipeline BuildRetry(int maxRetries, TimeSpan baseDelay, TimeProvider time, ILogger logger)
    {
        var builder = new ResiliencePipelineBuilder { TimeProvider = time };
        if (maxRetries > 0)   // Polly rejects zero attempts: no retries means no retry strategy
        {
            builder.AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = maxRetries,
                Delay = baseDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = false,
                ShouldHandle = new PredicateBuilder().Handle<TransientUpstreamException>(),
                OnRetry = args =>
                {
                    logger.LogWarning("BlockCypher request failed ({Reason}); retry {Attempt} in {Delay}",
                        args.Outcome.Exception?.Message, args.AttemptNumber + 1, args.RetryDelay);
                    return default;
                }
            });
        }

        return builder.Build();
    }

    private ResiliencePipeline BuildBreaker(CircuitBreakerOptions options, TimeProvider time, ILogger logger)
    {
        var durations = new BreakDurations(
            TimeSpan.FromSeconds(options.InitialBreakSeconds), TimeSpan.FromMinutes(options.MaxBreakMinutes), time);

        return new ResiliencePipelineBuilder { TimeProvider = time }
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                FailureRatio = options.FailureRatio,
                MinimumThroughput = options.MinimumThroughput,
                SamplingDuration = TimeSpan.FromSeconds(options.SamplingDurationSeconds),
                ShouldHandle = new PredicateBuilder().Handle<BlockCypherRateLimitedException>(),
                BreakDurationGenerator = _ => new ValueTask<TimeSpan>(durations.Next()),
                StateProvider = _state,
                OnOpened = args =>
                {
                    logger.LogWarning("Circuit opened: no requests to BlockCypher for {Duration}", args.BreakDuration);
                    return default;
                },
                OnHalfOpened = _ =>
                {
                    logger.LogInformation("Circuit half-open: sending one probe request");
                    return default;
                },
                OnClosed = _ =>
                {
                    durations.Reset();
                    logger.LogInformation("Circuit closed: BlockCypher answers again");
                    return default;
                }
            })
            .Build();
    }
}
