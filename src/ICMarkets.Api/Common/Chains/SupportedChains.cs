namespace ICMarkets.Api.Common.Chains;

/// <summary>The five blockchains the application collects data for.</summary>
public static class SupportedChains
{
    public static IReadOnlyList<ChainDefinition> All { get; } =
    [
        new("eth/main", "ETH.main", ChainKind.Ethereum),
        new("dash/main", "DASH.main", ChainKind.Utxo),
        new("btc/main", "BTC.main", ChainKind.Utxo),
        new("btc/test3", "BTC.test3", ChainKind.Utxo),
        new("ltc/main", "LTC.main", ChainKind.Utxo)
    ];

    public static ChainDefinition? Find(string key) =>
        All.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
}
