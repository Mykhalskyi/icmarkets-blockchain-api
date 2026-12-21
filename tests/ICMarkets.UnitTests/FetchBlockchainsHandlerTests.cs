using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ICMarkets.UnitTests;

public sealed class FetchBlockchainsHandlerTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 15, 0, TimeSpan.Zero);

    private readonly FakeBlockCypherClient _client = new();
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private List<BlockchainSnapshot> Stored() => _database.Context.Snapshots.AsNoTracking().ToList();

    private FetchBlockchainsHandler CreateHandler() =>
        new(_client, _database.Context, new FixedTimeProvider(Now), NullLogger<FetchBlockchainsHandler>.Instance);

    [Fact]
    public async Task Stores_one_snapshot_per_chain()
    {
        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        Assert.Equal(5, result.StoredCount);
        Assert.False(result.RateLimited);
        Assert.Equal(SupportedChains.All.Select(c => c.Key).Order(), Stored().Select(s => s.ChainKey).Order());
        Assert.All(Stored(), s => Assert.Equal(Now.UtcDateTime, s.CreatedAt));
    }

    [Fact]
    public async Task Fetches_only_the_chains_it_is_asked_for()
    {
        var chains = new[] { SupportedChains.Find("btc/main")!, SupportedChains.Find("ltc/main")! };

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(chains), CancellationToken.None);

        Assert.Equal(2, result.StoredCount);
        Assert.Equal(["btc/main", "ltc/main"], _client.Requested.Order());
        Assert.Equal(["btc/main", "ltc/main"], Stored().Select(s => s.ChainKey).Order());
    }

    [Fact]
    public async Task One_failing_chain_does_not_block_the_others()
    {
        _client.Throw("btc/test3", new BlockCypherException("HTTP 503"));

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        Assert.Equal(4, result.StoredCount);
        Assert.Equal(FetchStatus.Failed, result.Outcomes.Single(o => o.ChainKey == "btc/test3").Status);
        Assert.DoesNotContain(Stored(), s => s.ChainKey == "btc/test3");
        Assert.False(result.RateLimited);
    }

    [Fact]
    public async Task A_malformed_response_counts_as_a_failure_of_that_chain_only()
    {
        _client.Return("eth/main", Samples.Data("btc/main"));   // wrong body for the chain

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        Assert.Equal(FetchStatus.Failed, result.Outcomes.Single(o => o.ChainKey == "eth/main").Status);
        Assert.Equal(4, result.StoredCount);
    }

    [Fact]
    public async Task Rate_limiting_is_reported_and_other_chains_are_still_stored()
    {
        _client.Throw("eth/main", new BlockCypherRateLimitedException());

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        var eth = result.Outcomes.Single(o => o.ChainKey == "eth/main");
        Assert.Equal(FetchStatus.RateLimited, eth.Status);
        Assert.True(result.RateLimited);
        Assert.Equal(4, result.StoredCount);
        Assert.Equal(4, Stored().Count);
    }

    [Fact]
    public async Task An_open_circuit_is_reported_as_such_and_is_not_a_failure()
    {
        foreach (var chain in SupportedChains.All)
            _client.Throw(chain.Key, new BlockCypherCircuitOpenException(TimeSpan.FromSeconds(12)));

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        Assert.All(result.Outcomes, o =>
        {
            Assert.Equal(FetchStatus.CircuitOpen, o.Status);
            Assert.Equal(TimeSpan.FromSeconds(12), o.RetryAfter);
        });
        Assert.Empty(Stored());
    }

    [Fact]
    public async Task Nothing_is_saved_when_every_chain_fails()
    {
        foreach (var chain in SupportedChains.All) _client.Throw(chain.Key, new BlockCypherException("down"));

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        Assert.Equal(0, result.StoredCount);
        Assert.Empty(Stored());
    }

    [Fact]
    public async Task Caller_cancellation_is_propagated()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), cts.Token));
    }

    [Fact]
    public async Task A_response_identical_to_the_last_stored_one_is_not_stored_again()
    {
        await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        var second = await CreateHandler().HandleAsync(new FetchBlockchainsCommand(SupportedChains.All), CancellationToken.None);

        Assert.All(second.Outcomes, o => Assert.Equal(FetchStatus.Unchanged, o.Status));
        Assert.Equal(0, second.StoredCount);
        Assert.Equal(5, Stored().Count);
    }

    [Fact]
    public async Task A_change_in_any_field_of_the_response_is_stored()
    {
        await CreateHandler().HandleAsync(new FetchBlockchainsCommand([SupportedChains.Find("btc/main")!]), CancellationToken.None);
        // same block, but the mempool has grown
        var changed = Samples.Json("btc/main").Replace("\"unconfirmed_count\"", "\"unconfirmed_count\": 1, \"was_unconfirmed_count\"");
        _client.Return("btc/main", BlockCypherResponseParser.Parse(changed));

        var result = await CreateHandler().HandleAsync(new FetchBlockchainsCommand([SupportedChains.Find("btc/main")!]), CancellationToken.None);

        Assert.Equal(1, result.StoredCount);
        Assert.Equal(2, Stored().Count);
    }

    [Fact]
    public async Task Going_back_to_an_older_response_is_stored_because_only_the_latest_one_counts()
    {
        var btc = new FetchBlockchainsCommand([SupportedChains.Find("btc/main")!]);
        var original = Samples.Data("btc/main");
        var other = BlockCypherResponseParser.Parse(Samples.Json("btc/main").Replace("\"unconfirmed_count\"", "\"unconfirmed_count\": 1, \"was_unconfirmed_count\""));

        await CreateHandler().HandleAsync(btc, CancellationToken.None);
        _client.Return("btc/main", other);
        await CreateHandler().HandleAsync(btc, CancellationToken.None);
        _client.Return("btc/main", original);
        var third = await CreateHandler().HandleAsync(btc, CancellationToken.None);

        Assert.Equal(1, third.StoredCount);
        Assert.Equal(3, Stored().Count);
    }
}
