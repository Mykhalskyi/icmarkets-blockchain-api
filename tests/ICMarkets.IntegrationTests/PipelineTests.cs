using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using ICMarkets.Api.Features.GetBlockchainHistory;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ICMarkets.IntegrationTests;

/// <summary>The whole application: background collection -> real client -> stub BlockCypher -> SQLite -> read API.</summary>
public sealed class PipelineTests : IAsyncLifetime
{
    private const string SecretToken = "SECRET-TOKEN-123";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"icmarkets-int-{Guid.NewGuid():N}.db");
    private readonly CapturingLoggerProvider _logs = new();
    private StubBlockCypherServer _stub = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        _stub = await StubBlockCypherServer.StartAsync();
        _factory = Build(initialBackoffSeconds: "60", minDelayMs: "600000");
    }

    private WebApplicationFactory<Program> Build(string initialBackoffSeconds, string minDelayMs, string breakerMinimumThroughput = "1000") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
            b.UseSetting("BlockCypher:BaseUrl", _stub.BaseUrl + "/v1");
            b.UseSetting("BlockCypher:Token", SecretToken);
            b.UseSetting("BlockCypher:RetryBaseDelayMs", "1");
            b.UseSetting("Polling:Enabled", "true");
            // HttpClient request logging is muted in appsettings; turn it back on so the token test is meaningful
            b.UseSetting("Logging:LogLevel:System.Net.Http.HttpClient", "Trace");
            b.UseSetting("Polling:MinDelayMilliseconds", minDelayMs);   // large: one request per chain, do not hammer the stub
            b.UseSetting("Polling:InitialBackoffSeconds", initialBackoffSeconds);
            b.UseSetting("CircuitBreaker:InitialBreakSeconds", "60");
            b.UseSetting("CircuitBreaker:MinimumThroughput", breakerMinimumThroughput);   // high: only the 429 test wants the breaker to act
            b.ConfigureLogging(l => { l.SetMinimumLevel(LogLevel.Trace); l.AddProvider(_logs); });
        });

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _stub.DisposeAsync();
        foreach (var file in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(_dbPath) + "*"))
            try { File.Delete(file); } catch (IOException) { }
    }

    private async Task<int> TotalStoredAsync(HttpClient client)
    {
        var total = 0;
        foreach (var chain in SupportedChains.All)
        {
            var page = await client.GetFromJsonAsync<HistoryPage>($"/api/blockchains/{chain.Key}/history?limit=100", Json);
            total += page!.Items.Count;
        }
        return total;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition()) return;
            await Task.Delay(100);
        }
        throw new TimeoutException("Condition was not met in time.");
    }

    [Fact]
    public async Task Startup_cycle_stores_every_chain_and_the_api_serves_it()
    {
        var before = DateTime.UtcNow;
        var client = _factory.CreateClient();

        await WaitUntilAsync(async () => await TotalStoredAsync(client) >= 5, TimeSpan.FromSeconds(20));

        foreach (var chain in SupportedChains.All)
        {
            var page = (await client.GetFromJsonAsync<HistoryPage>($"/api/blockchains/{chain.Key}/history", Json))!;
            var snapshot = Assert.Single(page.Items);
            Assert.Equal(chain.Name, snapshot.Name);
            Assert.InRange(snapshot.CreatedAt, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
            Assert.Equal(chain.Kind == ChainKind.Ethereum, snapshot.Ethereum is not null);
            Assert.Equal(chain.Kind == ChainKind.Utxo, snapshot.FeesPerKb is not null);
            Assert.Equal(1, _stub.CountFor(chain.Key));
        }

        // data is stored exactly as the API returned it
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var raw = await db.Snapshots.AsNoTracking().Where(s => s.ChainKey == "btc/main").Select(s => s.RawJson).SingleAsync();
        Assert.Equal(StubBlockCypherServer.Sample("btc/main"), raw);
    }

    [Fact]
    public async Task A_failing_chain_is_retried_after_a_pause_and_recovers()
    {
        _factory.Dispose();
        _factory = Build(initialBackoffSeconds: "0.3", minDelayMs: "1000");   // failed chain waits max(0.3 s, 1 s)
        _stub.Script("btc/main", 503, 503, 503);   // the client's own retries (3 attempts) all fail
        var client = _factory.CreateClient();

        await WaitUntilAsync(async () =>
        {
            var page = await client.GetFromJsonAsync<HistoryPage>("/api/blockchains/btc/main/history", Json);
            return page!.Items.Count >= 1;
        }, TimeSpan.FromSeconds(20));

        Assert.True(_stub.CountFor("btc/main") >= 4);   // 3 failed attempts, then a successful retry
        Assert.All(_logs.Messages.Where(m => m.Contains("btc/main: Failed")), m => Assert.Contains("next attempt in", m));
    }

    [Fact]
    public async Task A_chain_that_keeps_failing_does_not_stop_the_other_chains()
    {
        _stub.Script("btc/test3", Enumerable.Repeat(503, 100).ToArray());   // the unreliable testnet is down all the time
        var client = _factory.CreateClient();
        string[] healthy = ["eth/main", "dash/main", "btc/main", "ltc/main"];

        await WaitUntilAsync(async () =>
        {
            var counts = await Task.WhenAll(healthy.Select(async chain =>
                (await client.GetFromJsonAsync<HistoryPage>($"/api/blockchains/{chain}/history", Json))!.Items.Count));
            return counts.All(count => count >= 1);
        }, TimeSpan.FromSeconds(20));

        var testnet = await client.GetFromJsonAsync<HistoryPage>("/api/blockchains/btc/test3/history", Json);
        Assert.Empty(testnet!.Items);
    }

    [Fact]
    public async Task A_slow_chain_does_not_delay_the_snapshots_of_the_others()
    {
        _stub.Delay("btc/test3", TimeSpan.FromSeconds(10));   // still waiting for its answer while the test checks the others
        var client = _factory.CreateClient();
        string[] others = ["eth/main", "dash/main", "btc/main", "ltc/main"];

        await WaitUntilAsync(async () =>
        {
            var counts = await Task.WhenAll(others.Select(async chain =>
                (await client.GetFromJsonAsync<HistoryPage>($"/api/blockchains/{chain}/history", Json))!.Items.Count));
            return counts.All(count => count >= 1);
        }, TimeSpan.FromSeconds(5));

        var slow = await client.GetFromJsonAsync<HistoryPage>("/api/blockchains/btc/test3/history", Json);
        Assert.Empty(slow!.Items);
    }

    [Fact]
    public async Task The_token_reaches_BlockCypher_but_never_the_logs()
    {
        var client = _factory.CreateClient();
        await WaitUntilAsync(async () => await TotalStoredAsync(client) >= 5, TimeSpan.FromSeconds(20));

        Assert.All(_stub.Requests, r => Assert.EndsWith("?token=" + SecretToken, r));
        Assert.Contains(_logs.Messages, m => m.StartsWith("System.Net.Http.HttpClient"));   // request logging really was on
        Assert.DoesNotContain(_logs.Messages, m => m.Contains(SecretToken));
    }

    [Fact]
    public async Task Rate_limiting_does_not_cause_a_request_storm_and_the_api_stays_up()
    {
        _factory.Dispose();
        _factory = Build(initialBackoffSeconds: "60", minDelayMs: "600000", breakerMinimumThroughput: "2");   // the breaker must act here
        _stub.ScriptAll(429, 429, 429, 429, 429, 429, 429, 429);
        var client = _factory.CreateClient();

        await WaitUntilAsync(() => Task.FromResult(_stub.Requests.Count >= 1), TimeSpan.FromSeconds(20));
        await Task.Delay(3000);   // would be plenty of time for a retry loop to show itself

        Assert.InRange(_stub.Requests.Count, 1, 3);   // only the requests the pacer let out before the first 429 was seen
        Assert.Contains(_logs.Messages, m => m.Contains("Circuit opened"));
        Assert.Equal(0, await TotalStoredAsync(client));
        Assert.Equal(System.Net.HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
}

internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<string> Messages { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Capture(Messages, categoryName);
    public void Dispose() { }

    private sealed class Capture(ConcurrentQueue<string> sink, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => sink.Enqueue($"{category}: {formatter(state, exception)} {exception}");
    }
}
