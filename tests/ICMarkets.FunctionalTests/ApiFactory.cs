using ICMarkets.Api.Common.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ICMarkets.FunctionalTests;

/// <summary>Hosts the API against a throw-away SQLite file with background collection switched off,
/// so these tests never contact BlockCypher.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"icmarkets-func-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
        builder.UseSetting("Polling:Enabled", "false");
        builder.UseSetting("BlockCypher:BaseUrl", "http://127.0.0.1:1/v1");   // unreachable on purpose
    }

    public async Task SeedAsync(params BlockchainSnapshot[] snapshots)
    {
        _ = Server;   // make sure the host (and the migration) has started
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Snapshots.AddRange(snapshots);
        await db.SaveChangesAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var file in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(_dbPath) + "*"))
            try { File.Delete(file); } catch (IOException) { }
    }
}

internal static class Seed
{
    public static BlockchainSnapshot Btc(DateTime createdAt, long height = 1) => new()
    {
        ChainKey = "btc/main", Name = "BTC.main", Height = height, Hash = $"hash-{height}",
        Time = createdAt, LatestUrl = "u", PreviousHash = "p", PreviousUrl = "pu",
        FeesPerKb = new UtxoFees { High = 3, Medium = 2, Low = 1 }, RawJson = "{}", CreatedAt = createdAt
    };

    public static BlockchainSnapshot Eth(DateTime createdAt) => new()
    {
        ChainKey = "eth/main", Name = "ETH.main", Height = 9, Hash = "h", Time = createdAt,
        LatestUrl = "u", PreviousHash = "p", PreviousUrl = "pu", RawJson = "{}", CreatedAt = createdAt,
        Ethereum = new EthereumFees
        {
            HighGasPrice = 33_258_166_811, MediumGasPrice = 2, LowGasPrice = 1,
            HighPriorityFee = 3, MediumPriorityFee = 2, LowPriorityFee = 1, BaseFee = 307_609_796
        }
    };

    public static DateTime Utc(int minute, int millis = 0) => new(2026, 12, 16, 10, minute, 0, millis, DateTimeKind.Utc);
}
