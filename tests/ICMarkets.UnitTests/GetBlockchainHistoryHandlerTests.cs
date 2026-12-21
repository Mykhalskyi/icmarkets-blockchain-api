using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Features.GetBlockchainHistory;

namespace ICMarkets.UnitTests;

public sealed class GetBlockchainHistoryHandlerTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private void Store(string chainKey, DateTime createdAt)
    {
        _database.Context.Snapshots.Add(SnapshotFactory.ToEntity(SupportedChains.Find(chainKey)!, Samples.Data(chainKey), createdAt));
        _database.Context.SaveChanges();
    }

    private Task<HistoryPage> History(string chainKey, int limit, HistoryCursor? after = null) =>
        new GetBlockchainHistoryHandler(_database.Context)
            .HandleAsync(new GetBlockchainHistoryQuery(chainKey, limit, after), CancellationToken.None);

    private static DateTime At(int hour) => new(2026, 12, 15, hour, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Returns_the_newest_snapshots_of_one_chain_first()
    {
        Store("btc/main", At(8));
        Store("btc/main", At(9));
        Store("btc/main", At(10));
        Store("ltc/main", At(11));

        var page = await History("btc/main", 2);

        Assert.Equal(new[] { At(10), At(9) }, page.Items.Select(i => i.CreatedAt));
    }

    [Fact]
    public async Task The_next_cursor_continues_with_older_snapshots_and_ends_on_the_last_page()
    {
        Store("btc/main", At(8));
        Store("btc/main", At(9));
        Store("btc/main", At(10));

        var first = await History("btc/main", 2);
        HistoryCursor.TryParse(first.NextCursor, out var cursor);
        var second = await History("btc/main", 2, cursor);

        Assert.NotNull(first.NextCursor);
        Assert.Equal(new[] { At(8) }, second.Items.Select(i => i.CreatedAt));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task A_page_that_exactly_exhausts_the_history_has_no_next_cursor()
    {
        Store("btc/main", At(8));
        Store("btc/main", At(9));

        var page = await History("btc/main", 2);

        Assert.Equal(2, page.Items.Count);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task Snapshots_with_the_same_timestamp_are_neither_skipped_nor_repeated()
    {
        foreach (var _ in Enumerable.Range(0, 5)) Store("btc/main", At(9));

        var seen = new List<long>();
        HistoryCursor? after = null;
        do
        {
            var page = await History("btc/main", 2, after);
            seen.AddRange(page.Items.Select(i => i.Id));
            after = HistoryCursor.TryParse(page.NextCursor, out var next) ? next : null;
        } while (after is not null);

        Assert.Equal(5, seen.Count);
        Assert.Equal(seen.Distinct().Count(), seen.Count);
        Assert.Equal(seen.OrderByDescending(id => id), seen);
    }

    [Fact]
    public async Task An_empty_history_is_an_empty_page()
    {
        var page = await History("eth/main", 10);

        Assert.Empty(page.Items);
        Assert.Null(page.NextCursor);
    }
}
