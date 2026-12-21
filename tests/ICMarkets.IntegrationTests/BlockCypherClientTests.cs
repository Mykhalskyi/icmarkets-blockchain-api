using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Chains;
using Polly.CircuitBreaker;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ICMarkets.IntegrationTests;

/// <summary>The real HTTP client talking to a local stub server.</summary>
public sealed class BlockCypherClientTests : IAsyncLifetime
{
    private StubBlockCypherServer _stub = null!;
    private static readonly ChainDefinition Btc = SupportedChains.Find("btc/main")!;

    public async Task InitializeAsync() => _stub = await StubBlockCypherServer.StartAsync();
    public async Task DisposeAsync() => await _stub.DisposeAsync();

    private BlockCypherResilience _resilience = null!;

    private BlockCypherClient CreateClient(string? token = null, int maxRetries = 2, CircuitBreakerOptions? breaker = null)
    {
        var options = Options.Create(new BlockCypherOptions
        {
            BaseUrl = _stub.BaseUrl + "/v1", Token = token, MaxRetries = maxRetries,
            RetryBaseDelayMs = 1, RequestsPerSecond = 100
        });
        _resilience = new BlockCypherResilience(breaker ?? Breaker(), maxRetries, TimeSpan.FromMilliseconds(1),
            TimeProvider.System, NullLogger<BlockCypherResilience>.Instance);
        var http = new HttpClient { BaseAddress = new Uri(_stub.BaseUrl + "/v1/") };
        return new BlockCypherClient(http, options, new RequestPacer(options), _resilience);
    }

    private static CircuitBreakerOptions Breaker(int minimumThroughput = 20, double breakSeconds = 60) =>
        new() { FailureRatio = 0.5, MinimumThroughput = minimumThroughput, InitialBreakSeconds = breakSeconds };

    [Fact]
    public async Task Returns_the_parsed_body_and_the_original_json()
    {
        var data = await CreateClient().GetChainAsync(Btc, CancellationToken.None);

        Assert.Equal("BTC.main", data.Body.Name);
        Assert.Equal(StubBlockCypherServer.Sample("btc/main"), data.RawJson);
        Assert.Equal(["/v1/btc/main"], _stub.Requests);
    }

    [Fact]
    public async Task Http_429_is_reported_immediately_and_never_retried()
    {
        _stub.Script("btc/main", 429, 200);

        await Assert.ThrowsAsync<BlockCypherRateLimitedException>(
            () => CreateClient().GetChainAsync(Btc, CancellationToken.None));

        Assert.Equal(1, _stub.CountFor("btc/main"));
    }

    [Fact]
    public async Task Server_errors_are_retried_until_the_call_succeeds()
    {
        _stub.Script("btc/main", 503, 502, 200);

        var data = await CreateClient().GetChainAsync(Btc, CancellationToken.None);

        Assert.Equal("BTC.main", data.Body.Name);
        Assert.Equal(3, _stub.CountFor("btc/main"));
    }

    [Fact]
    public async Task Persistent_server_errors_give_up_after_the_configured_retries()
    {
        _stub.Script("btc/main", 500, 500, 500, 500);

        await Assert.ThrowsAsync<BlockCypherException>(() => CreateClient(maxRetries: 2).GetChainAsync(Btc, CancellationToken.None));

        Assert.Equal(3, _stub.CountFor("btc/main"));
    }

    [Fact]
    public async Task Client_errors_other_than_429_are_not_retried()
    {
        _stub.Script("btc/main", 404, 200);

        await Assert.ThrowsAsync<BlockCypherException>(() => CreateClient().GetChainAsync(Btc, CancellationToken.None));

        Assert.Equal(1, _stub.CountFor("btc/main"));
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_a_response_error()
    {
        _stub.SetBody("btc/main", "<html>maintenance</html>");

        await Assert.ThrowsAsync<BlockCypherResponseException>(() => CreateClient().GetChainAsync(Btc, CancellationToken.None));
    }

    [Fact]
    public async Task The_token_is_sent_as_a_query_parameter_only_when_configured()
    {
        await CreateClient(token: "abc123").GetChainAsync(Btc, CancellationToken.None);
        await CreateClient().GetChainAsync(Btc, CancellationToken.None);

        Assert.Equal(["/v1/btc/main?token=abc123", "/v1/btc/main"], _stub.Requests);
    }

    [Fact]
    public async Task Http_429_answers_open_the_circuit_so_the_next_requests_are_not_sent_at_all()
    {
        _stub.Script("btc/main", 429, 429);
        var client = CreateClient(breaker: Breaker(minimumThroughput: 2, breakSeconds: 60));

        await Assert.ThrowsAsync<BlockCypherRateLimitedException>(() => client.GetChainAsync(Btc, CancellationToken.None));
        await Assert.ThrowsAsync<BlockCypherRateLimitedException>(() => client.GetChainAsync(Btc, CancellationToken.None));
        var rejected = await Assert.ThrowsAsync<BlockCypherCircuitOpenException>(() => client.GetChainAsync(Btc, CancellationToken.None));
        await Assert.ThrowsAsync<BlockCypherCircuitOpenException>(
            () => client.GetChainAsync(SupportedChains.Find("ltc/main")!, CancellationToken.None));

        Assert.Equal(CircuitState.Open, _resilience.State);
        Assert.InRange(rejected.RetryAfter, TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(60));
        Assert.Equal(2, _stub.Requests.Count);   // the rejected calls never reached the server
    }

    [Fact]
    public async Task After_the_break_a_probe_request_decides_and_success_closes_the_circuit()
    {
        _stub.Script("btc/main", 429, 429);   // then 200
        var client = CreateClient(breaker: Breaker(minimumThroughput: 2, breakSeconds: 0.6));
        await Assert.ThrowsAsync<BlockCypherRateLimitedException>(() => client.GetChainAsync(Btc, CancellationToken.None));
        await Assert.ThrowsAsync<BlockCypherRateLimitedException>(() => client.GetChainAsync(Btc, CancellationToken.None));
        Assert.Equal(CircuitState.Open, _resilience.State);

        await Task.Delay(700);
        var data = await client.GetChainAsync(Btc, CancellationToken.None);   // the probe

        Assert.Equal("BTC.main", data.Body.Name);
        Assert.Equal(CircuitState.Closed, _resilience.State);
        Assert.Equal(3, _stub.CountFor("btc/main"));
    }

    [Fact]
    public async Task A_failed_probe_keeps_the_circuit_open_for_twice_as_long()
    {
        _stub.Script("btc/main", 429, 429, 429);
        var client = CreateClient(breaker: Breaker(minimumThroughput: 2, breakSeconds: 0.6));
        for (var i = 0; i < 2; i++)
            await Assert.ThrowsAsync<BlockCypherRateLimitedException>(() => client.GetChainAsync(Btc, CancellationToken.None));
        await Task.Delay(700);

        await Assert.ThrowsAsync<BlockCypherRateLimitedException>(() => client.GetChainAsync(Btc, CancellationToken.None));   // failed probe
        var rejected = await Assert.ThrowsAsync<BlockCypherCircuitOpenException>(() => client.GetChainAsync(Btc, CancellationToken.None));

        Assert.Equal(CircuitState.Open, _resilience.State);
        Assert.InRange(rejected.RetryAfter, TimeSpan.FromSeconds(0.8), TimeSpan.FromSeconds(1.2));   // 0.6 s doubled
    }

    [Fact]
    public async Task Server_errors_are_retried_but_never_open_the_circuit()
    {
        _stub.Script("btc/main", 503, 503, 503, 503, 503, 503);
        var client = CreateClient(maxRetries: 2, breaker: Breaker(minimumThroughput: 2));

        for (var i = 0; i < 2; i++)
            await Assert.ThrowsAsync<BlockCypherException>(() => client.GetChainAsync(Btc, CancellationToken.None));

        Assert.Equal(CircuitState.Closed, _resilience.State);
        Assert.Equal(6, _stub.CountFor("btc/main"));   // 2 calls x (1 attempt + 2 retries): nothing was held back
    }

    [Fact]
    public async Task A_request_error_such_as_404_does_not_count_against_the_circuit()
    {
        _stub.Script("btc/main", 404, 404, 404, 404, 404, 404);
        var client = CreateClient(breaker: Breaker(minimumThroughput: 2));

        for (var i = 0; i < 4; i++)
            await Assert.ThrowsAsync<BlockCypherException>(() => client.GetChainAsync(Btc, CancellationToken.None));

        Assert.Equal(CircuitState.Closed, _resilience.State);
    }

    [Fact]
    public async Task A_cancelled_request_does_not_disturb_the_circuit()
    {
        var client = CreateClient();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetChainAsync(Btc, cts.Token));
        var data = await client.GetChainAsync(Btc, CancellationToken.None);

        Assert.Equal("BTC.main", data.Body.Name);
        Assert.Equal(CircuitState.Closed, _resilience.State);
    }
}
