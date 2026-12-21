using ICMarkets.Api.Common.Chains;

namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>Body of a BlockCypher chain endpoint. Chain-specific fields are nullable.</summary>
public sealed record BlockCypherChainResponse
{
    public string? Name { get; init; }
    public long? Height { get; init; }
    public string? Hash { get; init; }
    public string? Time { get; init; }
    public string? LatestUrl { get; init; }
    public string? PreviousHash { get; init; }
    public string? PreviousUrl { get; init; }
    public int? PeerCount { get; init; }
    public int? UnconfirmedCount { get; init; }
    public long? LastForkHeight { get; init; }
    public string? LastForkHash { get; init; }

    public long? HighFeePerKb { get; init; }
    public long? MediumFeePerKb { get; init; }
    public long? LowFeePerKb { get; init; }

    public long? HighGasPrice { get; init; }
    public long? MediumGasPrice { get; init; }
    public long? LowGasPrice { get; init; }
    public long? HighPriorityFee { get; init; }
    public long? MediumPriorityFee { get; init; }
    public long? LowPriorityFee { get; init; }
    public long? BaseFee { get; init; }
}

/// <summary>A parsed response together with the original JSON text.</summary>
public sealed record BlockCypherChainData(string RawJson, BlockCypherChainResponse Body);

public interface IBlockCypherClient
{
    Task<BlockCypherChainData> GetChainAsync(ChainDefinition chain, CancellationToken cancellationToken);
}

/// <summary>Any failure while calling BlockCypher.</summary>
public class BlockCypherException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>HTTP 429. BlockCypher sends no Retry-After header, so the circuit breaker decides how long to wait.</summary>
public sealed class BlockCypherRateLimitedException()
    : BlockCypherException("BlockCypher rate limit reached (HTTP 429).");

/// <summary>The circuit breaker is open: the request was not sent at all.</summary>
public sealed class BlockCypherCircuitOpenException(TimeSpan retryAfter)
    : BlockCypherException($"Circuit breaker is open; BlockCypher is not contacted for another {retryAfter}.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>The response could not be understood (invalid JSON or missing fields).</summary>
public sealed class BlockCypherResponseException(string message, Exception? inner = null) : BlockCypherException(message, inner);
