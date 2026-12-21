namespace ICMarkets.Api.Features.FetchBlockchains;

public enum FetchStatus
{
    Stored,

    /// <summary>The response is identical to the last stored one, so nothing new was saved.</summary>
    Unchanged,

    /// <summary>HTTP 429: the shared quota is used up.</summary>
    RateLimited,

    /// <summary>Not requested: the circuit breaker is open.</summary>
    CircuitOpen,

    Failed
}

/// <param name="RetryAfter">For <see cref="FetchStatus.CircuitOpen"/>: when the circuit breaker lets requests through again.</param>
public sealed record ChainFetchOutcome(string ChainKey, FetchStatus Status, string? Error = null, TimeSpan? RetryAfter = null);

public sealed record FetchCycleResult(IReadOnlyList<ChainFetchOutcome> Outcomes)
{
    public bool RateLimited => Outcomes.Any(o => o.Status == FetchStatus.RateLimited);
    public int StoredCount => Outcomes.Count(o => o.Status == FetchStatus.Stored);
}
