using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;

namespace ICMarkets.Api.Features.FetchBlockchains;

/// <summary>Turns a BlockCypher answer into a stored snapshot (the write side of the slice).</summary>
public static class SnapshotFactory
{
    public static BlockchainSnapshot ToEntity(ChainDefinition chain, BlockCypherChainData data, DateTime createdAtUtc)
    {
        var body = data.Body;
        var name = Require(body.Name, "name");
        if (!string.Equals(name, chain.Name, StringComparison.OrdinalIgnoreCase))
            throw new BlockCypherResponseException($"Expected chain '{chain.Name}' but the API returned '{name}'.");

        var snapshot = new BlockchainSnapshot();
        if (chain.Kind == ChainKind.Ethereum)
        {
            snapshot.Ethereum = new EthereumFees
            {
                HighGasPrice = Require(body.HighGasPrice, "high_gas_price"),
                MediumGasPrice = Require(body.MediumGasPrice, "medium_gas_price"),
                LowGasPrice = Require(body.LowGasPrice, "low_gas_price"),
                HighPriorityFee = Require(body.HighPriorityFee, "high_priority_fee"),
                MediumPriorityFee = Require(body.MediumPriorityFee, "medium_priority_fee"),
                LowPriorityFee = Require(body.LowPriorityFee, "low_priority_fee"),
                BaseFee = Require(body.BaseFee, "base_fee")
            };
        }
        else
        {
            snapshot.FeesPerKb = new UtxoFees
            {
                High = Require(body.HighFeePerKb, "high_fee_per_kb"),
                Medium = Require(body.MediumFeePerKb, "medium_fee_per_kb"),
                Low = Require(body.LowFeePerKb, "low_fee_per_kb")
            };
        }

        snapshot.ChainKey = chain.Key;
        snapshot.Name = name;
        snapshot.Height = Require(body.Height, "height");
        snapshot.Hash = Require(body.Hash, "hash");
        snapshot.Time = BlockCypherTime.Parse(Require(body.Time, "time"));
        snapshot.LatestUrl = Require(body.LatestUrl, "latest_url");
        snapshot.PreviousHash = Require(body.PreviousHash, "previous_hash");
        snapshot.PreviousUrl = Require(body.PreviousUrl, "previous_url");
        snapshot.PeerCount = body.PeerCount ?? 0;
        snapshot.UnconfirmedCount = body.UnconfirmedCount ?? 0;
        snapshot.LastForkHeight = body.LastForkHeight;
        snapshot.LastForkHash = body.LastForkHash;
        snapshot.RawJson = data.RawJson;
        snapshot.CreatedAt = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
        return snapshot;
    }

    private static string Require(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new BlockCypherResponseException($"Field '{field}' is missing.") : value;

    private static long Require(long? value, string field) =>
        value ?? throw new BlockCypherResponseException($"Field '{field}' is missing.");
}
