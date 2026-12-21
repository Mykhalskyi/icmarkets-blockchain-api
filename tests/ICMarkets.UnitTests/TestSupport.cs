using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ICMarkets.UnitTests;

internal static class Samples
{
    public static string Json(string chainKey) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", chainKey.Replace('/', '-') + ".json"));

    public static BlockCypherChainData Data(string chainKey) => BlockCypherResponseParser.Parse(Json(chainKey));
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>Answers from the captured samples unless a behaviour is configured for the chain.</summary>
internal sealed class FakeBlockCypherClient : IBlockCypherClient
{
    private readonly Dictionary<string, Func<Task<BlockCypherChainData>>> _overrides = new();
    public List<string> Requested { get; } = [];

    public void Throw(string chainKey, Exception exception) =>
        _overrides[chainKey] = () => Task.FromException<BlockCypherChainData>(exception);

    public void Return(string chainKey, BlockCypherChainData data) =>
        _overrides[chainKey] = () => Task.FromResult(data);

    public Task<BlockCypherChainData> GetChainAsync(ChainDefinition chain, CancellationToken cancellationToken)
    {
        lock (Requested) Requested.Add(chain.Key);
        cancellationToken.ThrowIfCancellationRequested();
        return _overrides.TryGetValue(chain.Key, out var behaviour)
            ? behaviour()
            : Task.FromResult(Samples.Data(chain.Key));
    }
}

/// <summary>A real, empty SQLite database in memory with the schema of the model.</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDatabase()
    {
        _connection.Open();
        Context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        Context.Database.EnsureCreated();
    }

    public AppDbContext Context { get; }

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }
}
