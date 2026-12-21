using System.Text.Json.Nodes;
using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Features.GetBlockchainHistory;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;

namespace ICMarkets.UnitTests;

public class SnapshotMappingTests
{
    private static readonly DateTime CreatedAt = new(2026, 12, 15, 8, 30, 0, 123, DateTimeKind.Utc);

    public static TheoryData<string> AllChains() => new(SupportedChains.All.Select(c => c.Key));

    [Theory]
    [MemberData(nameof(AllChains))]
    public void Every_captured_sample_maps_to_a_snapshot_with_the_fees_of_its_kind(string key)
    {
        var chain = SupportedChains.Find(key)!;
        var data = Samples.Data(key);

        var entity = SnapshotFactory.ToEntity(chain, data, CreatedAt);

        Assert.Equal(chain.Kind == ChainKind.Ethereum, entity.Ethereum is not null);
        Assert.Equal(chain.Kind == ChainKind.Utxo, entity.FeesPerKb is not null);
        Assert.Equal(key, entity.ChainKey);
        Assert.Equal(chain.Name, entity.Name);
        Assert.Equal(CreatedAt, entity.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, entity.Time.Kind);
        Assert.Equal(data.RawJson, entity.RawJson);          // stored exactly as received
        Assert.NotNull(entity.LastForkHash);
    }

    [Fact]
    public void Utxo_fields_are_mapped()
    {
        var entity = SnapshotFactory.ToEntity(
            SupportedChains.Find("btc/main")!, Samples.Data("btc/main"), CreatedAt);

        Assert.Equal(980160, entity.Height);
        Assert.Equal(3026, entity.FeesPerKb!.High);
        Assert.Equal(2158, entity.FeesPerKb!.Medium);
        Assert.Equal(1756, entity.FeesPerKb!.Low);
        Assert.Equal(324, entity.PeerCount);
        Assert.Equal(4260, entity.UnconfirmedCount);
        Assert.Equal(974400, entity.LastForkHeight);
    }

    [Fact]
    public void Ethereum_values_beyond_32_bits_are_kept()
    {
        var entity = SnapshotFactory.ToEntity(
            SupportedChains.Find("eth/main")!, Samples.Data("eth/main"), CreatedAt);

        Assert.Equal(33_258_166_811L, entity.Ethereum!.HighGasPrice);
        Assert.Equal(307_609_796L, entity.Ethereum!.BaseFee);
        Assert.Equal(0, entity.PeerCount);
    }

    [Fact]
    public void Fork_fields_are_optional()
    {
        var node = JsonNode.Parse(Samples.Json("btc/main"))!.AsObject();
        node.Remove("last_fork_height");
        node.Remove("last_fork_hash");
        var json = node.ToJsonString();

        var entity = SnapshotFactory.ToEntity(SupportedChains.Find("btc/main")!,
            BlockCypherResponseParser.Parse(json), CreatedAt);

        Assert.Null(entity.LastForkHeight);
        Assert.Null(entity.LastForkHash);
    }

    [Fact]
    public void A_response_of_the_wrong_chain_is_rejected()
    {
        Assert.Throws<BlockCypherResponseException>(() => SnapshotFactory.ToEntity(
            SupportedChains.Find("ltc/main")!, Samples.Data("btc/main"), CreatedAt));
    }

    [Fact]
    public void Ethereum_response_without_gas_fields_is_rejected()
    {
        // btc/main body labelled as ETH: name matches nothing, so relabel it
        var json = Samples.Json("btc/main").Replace("BTC.main", "ETH.main");
        Assert.Throws<BlockCypherResponseException>(() => SnapshotFactory.ToEntity(
            SupportedChains.Find("eth/main")!, BlockCypherResponseParser.Parse(json), CreatedAt));
    }

    [Fact]
    public void Invalid_json_is_reported_as_a_response_error()
    {
        Assert.Throws<BlockCypherResponseException>(() => BlockCypherResponseParser.Parse("<html>nope</html>"));
    }

    [Fact]
    public void Dto_exposes_only_the_fields_of_its_chain_kind()
    {
        var utxo = BlockchainSnapshotDto.From(SnapshotFactory.ToEntity(
            SupportedChains.Find("ltc/main")!, Samples.Data("ltc/main"), CreatedAt));
        var eth = BlockchainSnapshotDto.From(SnapshotFactory.ToEntity(
            SupportedChains.Find("eth/main")!, Samples.Data("eth/main"), CreatedAt));

        Assert.Equal(new FeesPerKbDto(11838, 9358, 7427), utxo.FeesPerKb);
        Assert.Null(utxo.Ethereum);
        Assert.Null(eth.FeesPerKb);
        Assert.Equal(307_609_796L, eth.Ethereum!.BaseFee);
        Assert.Equal(CreatedAt, eth.CreatedAt);
    }
}
