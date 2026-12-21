namespace ICMarkets.Api.Common.Chains;

/// <summary>Response schema family of a blockchain endpoint.</summary>
public enum ChainKind
{
    /// <summary>Bitcoin-like chains: fees are reported per kilobyte.</summary>
    Utxo,

    /// <summary>Ethereum: gas price, priority fee and base fee are reported.</summary>
    Ethereum
}

/// <summary>A blockchain exposed by the BlockCypher API.</summary>
/// <param name="Key">Path below the API version, e.g. <c>btc/main</c>.</param>
/// <param name="Name">Name reported by the API, e.g. <c>BTC.main</c>.</param>
/// <param name="Kind">Response schema of the chain.</param>
public sealed record ChainDefinition(string Key, string Name, ChainKind Kind);
