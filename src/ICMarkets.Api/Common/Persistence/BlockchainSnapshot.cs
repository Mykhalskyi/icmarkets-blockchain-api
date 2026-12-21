namespace ICMarkets.Api.Common.Persistence;

/// <summary>
/// State of a blockchain as returned by BlockCypher at the moment of one request.
/// Chain-specific fees are not inherited but composed: a snapshot has either <see cref="FeesPerKb"/> or
/// <see cref="Ethereum"/> (both are stored as columns of the same table).
/// </summary>
public sealed class BlockchainSnapshot
{
    public long Id { get; set; }

    /// <summary>Chain path, e.g. <c>btc/main</c>.</summary>
    public string ChainKey { get; set; } = string.Empty;

    /// <summary>Name reported by the API, e.g. <c>BTC.main</c>.</summary>
    public string Name { get; set; } = string.Empty;

    public long Height { get; set; }
    public string Hash { get; set; } = string.Empty;

    /// <summary>The API's <c>time</c> field (UTC, 100 ns precision; the raw JSON keeps the original).</summary>
    public DateTime Time { get; set; }

    public string LatestUrl { get; set; } = string.Empty;
    public string PreviousHash { get; set; } = string.Empty;
    public string PreviousUrl { get; set; } = string.Empty;
    public int PeerCount { get; set; }
    public int UnconfirmedCount { get; set; }

    /// <summary>Optional: absent when there is no competing fork.</summary>
    public long? LastForkHeight { get; set; }
    public string? LastForkHash { get; set; }

    /// <summary>The unmodified JSON body returned by the API.</summary>
    public string RawJson { get; set; } = string.Empty;

    /// <summary>UTC time at which the request to the BlockCypher endpoint was made.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Set for BTC (main, test3), LTC and DASH; null for ETH.</summary>
    public UtxoFees? FeesPerKb { get; set; }

    /// <summary>Set for ETH; null for the other chains.</summary>
    public EthereumFees? Ethereum { get; set; }
}

/// <summary>Fees per kilobyte (BTC, LTC, DASH).</summary>
public sealed class UtxoFees
{
    public long High { get; set; }
    public long Medium { get; set; }
    public long Low { get; set; }
}

/// <summary>Gas prices and fees (ETH).</summary>
public sealed class EthereumFees
{
    public long HighGasPrice { get; set; }
    public long MediumGasPrice { get; set; }
    public long LowGasPrice { get; set; }
    public long HighPriorityFee { get; set; }
    public long MediumPriorityFee { get; set; }
    public long LowPriorityFee { get; set; }
    public long BaseFee { get; set; }
}
