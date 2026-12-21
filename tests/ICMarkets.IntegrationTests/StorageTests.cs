using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Features.GetBlockchainHistory;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;
using ICMarkets.Api.Common.BlockCypher;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ICMarkets.IntegrationTests;

/// <summary>The unit of work and the history query against a real (in-memory) SQLite database created by the migrations.</summary>
public sealed class StorageTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        await _db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<HistoryPage> History(string chain, int limit, HistoryCursor? after = null) =>
        await new GetBlockchainHistoryHandler(_db).HandleAsync(new GetBlockchainHistoryQuery(chain, limit, after), CancellationToken.None);

    private async Task<BlockchainSnapshot> Stored(string chain) =>
        await _db.Snapshots.AsNoTracking().SingleAsync(s => s.ChainKey == chain);

    private static BlockchainSnapshot Snapshot(string key, DateTime createdAt)
    {
        var data = BlockCypherResponseParser.Parse(StubBlockCypherServer.Sample(key));
        return SnapshotFactory.ToEntity(SupportedChains.Find(key)!, data, createdAt);
    }

    private static DateTime T(int second, int millis = 0) => new(2026, 12, 16, 12, 0, second, millis, DateTimeKind.Utc);

    private async Task SaveAsync(params BlockchainSnapshot[] snapshots)
    {
        _db.Snapshots.AddRange(snapshots);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task History_is_newest_first_including_sub_second_differences()
    {
        await SaveAsync(
            Snapshot("btc/main", T(0)), Snapshot("btc/main", T(0, 450)), Snapshot("btc/main", T(0, 500)),
            Snapshot("btc/main", T(1)), Snapshot("btc/main", T(0, 5)));

        var page = await History("btc/main", 10);

        Assert.Equal([T(1), T(0, 500), T(0, 450), T(0, 5), T(0)], page.Items.Select(i => i.CreatedAt));
    }

    [Fact]
    public async Task History_contains_only_the_requested_chain_and_continues_after_the_cursor()
    {
        await SaveAsync(
            Snapshot("btc/main", T(1)), Snapshot("btc/main", T(2)), Snapshot("btc/main", T(3)),
            Snapshot("ltc/main", T(9)), Snapshot("eth/main", T(8)));

        var first = await History("btc/main", 2);
        HistoryCursor.TryParse(first.NextCursor, out var cursor);
        var second = await History("btc/main", 2, cursor);

        Assert.Equal([T(3), T(2)], first.Items.Select(i => i.CreatedAt));
        Assert.Equal([T(1)], second.Items.Select(i => i.CreatedAt));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task History_of_both_kinds_carries_their_fees_without_reading_the_raw_json()
    {
        await SaveAsync(Snapshot("eth/main", T(1)), Snapshot("dash/main", T(2)));

        var eth = (await History("eth/main", 1)).Items.Single();
        var dash = (await History("dash/main", 1)).Items.Single();

        Assert.Equal(33_258_166_811, eth.Ethereum!.HighGasPrice);
        Assert.Null(eth.FeesPerKb);
        Assert.Equal(25386, dash.FeesPerKb!.High);
        Assert.Null(dash.Ethereum);
    }

    [Fact]
    public async Task The_history_index_covers_the_order_and_the_cursor_condition()
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = """
            EXPLAIN QUERY PLAN SELECT Id FROM BlockchainSnapshots
            WHERE ChainKey = 'btc/main' AND CreatedAt <= '2026-12-16' AND (CreatedAt < '2026-12-16' OR Id < 5)
            ORDER BY CreatedAt DESC, Id DESC LIMIT 20
            """;
        await using var reader = await command.ExecuteReaderAsync();
        var plan = new List<string>();
        while (await reader.ReadAsync()) plan.Add(reader.GetString(3));

        Assert.Single(plan);
        Assert.Contains("IX_BlockchainSnapshots_ChainKey_CreatedAt_Id", plan[0]);
        Assert.Contains("CreatedAt<?", plan[0]);   // an index range, not a scan of the whole chain
    }

    [Fact]
    public async Task Both_snapshot_kinds_round_trip_with_utc_times_and_raw_json()
    {
        await SaveAsync(Snapshot("eth/main", T(1)), Snapshot("dash/main", T(2)));

        var eth = await Stored("eth/main");
        var dash = await Stored("dash/main");

        Assert.Equal(33_258_166_811, eth.Ethereum!.HighGasPrice);
        Assert.Equal(DateTimeKind.Utc, eth.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, eth.Time.Kind);
        Assert.Equal(new DateTime(2026, 12, 14, 16, 48, 15, DateTimeKind.Utc).AddTicks(1387845), eth.Time);
        Assert.Equal(StubBlockCypherServer.Sample("eth/main"), eth.RawJson);
        Assert.Equal(25386, dash.FeesPerKb!.High);
    }

    [Fact]
    public async Task Optional_fork_fields_are_stored_as_null_when_absent()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(StubBlockCypherServer.Sample("btc/main"))!.AsObject();
        json.Remove("last_fork_height");
        json.Remove("last_fork_hash");
        var data = BlockCypherResponseParser.Parse(json.ToJsonString());
        await SaveAsync(SnapshotFactory.ToEntity(SupportedChains.Find("btc/main")!, data, T(1)));

        var stored = await Stored("btc/main");

        Assert.Null(stored.LastForkHeight);
        Assert.Null(stored.LastForkHash);
    }

    [Fact]
    public async Task Fees_of_both_kinds_are_columns_of_one_table_and_the_other_kind_stays_null()
    {
        await SaveAsync(Snapshot("eth/main", T(1)), Snapshot("btc/main", T(2)));

        await using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT ChainKey, HighGasPrice IS NOT NULL, HighFeePerKb IS NOT NULL
            FROM BlockchainSnapshots ORDER BY ChainKey
            """;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add($"{reader.GetString(0)} gas={reader.GetBoolean(1)} fee={reader.GetBoolean(2)}");

        Assert.Equal(["btc/main gas=False fee=True", "eth/main gas=True fee=False"], rows);
    }
}
