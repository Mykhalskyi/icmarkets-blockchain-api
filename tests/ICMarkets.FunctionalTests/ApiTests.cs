using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ICMarkets.Api.Features.GetBlockchainHistory;

namespace ICMarkets.FunctionalTests;

public sealed class ApiTests : IDisposable
{
    // a fresh host and database per test keeps the tests independent
    private readonly ApiFactory factory = new();

    public void Dispose() => factory.Dispose();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Health_endpoint_reports_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Swagger_document_describes_the_history_endpoint()
    {
        var client = factory.CreateClient();

        var doc = await client.GetStringAsync("/swagger/v1/swagger.json");
        var ui = await client.GetAsync("/swagger/index.html");

        Assert.Contains("/api/blockchains/{coin}/{chain}/history", doc);
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
    }

    [Fact]
    public async Task History_is_ordered_by_created_at_descending_and_limited_to_the_chain()
    {
        await factory.SeedAsync(
            Seed.Btc(Seed.Utc(1), 1), Seed.Btc(Seed.Utc(3), 3), Seed.Btc(Seed.Utc(2, 500), 25),
            Seed.Btc(Seed.Utc(2, 450), 245), Seed.Btc(Seed.Utc(2), 2), Seed.Eth(Seed.Utc(9)));

        var page = await factory.CreateClient()
            .GetFromJsonAsync<HistoryPage>("/api/blockchains/btc/main/history?limit=100", Json);

        Assert.NotNull(page);
        var heights = page.Items.Where(i => i.Hash.StartsWith("hash-")).Select(i => i.Height).ToList();
        Assert.Equal([3L, 25L, 245L, 2L, 1L], heights);
        Assert.Equal(page.Items.OrderByDescending(i => i.CreatedAt).Select(i => i.Id), page.Items.Select(i => i.Id));
        Assert.All(page.Items, i => Assert.Equal("btc/main", i.ChainKey));
    }

    [Fact]
    public async Task History_is_read_page_by_page_with_the_next_cursor()
    {
        await factory.SeedAsync(Enumerable.Range(0, 5).Select(i => Seed.Btc(Seed.Utc(20 + i), 100 + i)).ToArray());
        var client = factory.CreateClient();

        var first = await client.GetFromJsonAsync<HistoryPage>("/api/blockchains/btc/main/history?limit=2", Json);
        var second = await client.GetFromJsonAsync<HistoryPage>(
            $"/api/blockchains/btc/main/history?limit=2&cursor={first!.NextCursor}", Json);
        var third = await client.GetFromJsonAsync<HistoryPage>(
            $"/api/blockchains/btc/main/history?limit=2&cursor={second!.NextCursor}", Json);

        Assert.Equal([104L, 103L], first.Items.Select(i => i.Height));
        Assert.Equal([102L, 101L], second.Items.Select(i => i.Height));
        Assert.Equal([100L], third!.Items.Select(i => i.Height));
        Assert.Null(third.NextCursor);
    }

    [Fact]
    public async Task Ethereum_history_exposes_gas_fields_and_utxo_chains_expose_fees()
    {
        await factory.SeedAsync(Seed.Eth(Seed.Utc(40)), Seed.Btc(Seed.Utc(41), 77));
        var client = factory.CreateClient();

        var eth = await client.GetFromJsonAsync<HistoryPage>("/api/blockchains/eth/main/history", Json);
        var btc = await client.GetFromJsonAsync<HistoryPage>("/api/blockchains/btc/main/history", Json);

        Assert.Equal(33_258_166_811, eth!.Items[0].Ethereum!.HighGasPrice);
        Assert.Null(eth.Items[0].FeesPerKb);
        Assert.NotNull(btc!.Items[0].FeesPerKb);
        Assert.Null(btc.Items[0].Ethereum);
    }

    [Fact]
    public async Task Json_uses_camel_case_and_utc_timestamps()
    {
        await factory.SeedAsync(Seed.Btc(Seed.Utc(50, 250), 5));

        var body = await factory.CreateClient().GetStringAsync("/api/blockchains/btc/main/history?limit=1");

        Assert.Contains("\"createdAt\":\"2026-12-16T10:50:00.25Z\"", body);
        Assert.Contains("\"feesPerKb\"", body);
    }

    [Theory]
    [InlineData("/api/blockchains/doge/main/history")]
    [InlineData("/api/blockchains/btc/test4/history")]
    public async Task Unknown_chain_returns_404_problem_details(string url)
    {
        var response = await factory.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Supported", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=-1")]
    [InlineData("limit=101")]
    [InlineData("limit=abc")]
    [InlineData("cursor=not-a-cursor")]
    public async Task Invalid_paging_returns_400(string query)
    {
        var response = await factory.CreateClient().GetAsync($"/api/blockchains/btc/main/history?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_api_is_read_only()
    {
        var response = await factory.CreateClient().PostAsync("/api/blockchains/btc/main/history", null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Cors_allows_cross_origin_reads()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("Origin", "https://example.org");

        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }
}
