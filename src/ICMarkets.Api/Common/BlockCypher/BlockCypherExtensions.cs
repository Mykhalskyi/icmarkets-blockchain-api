using Microsoft.Extensions.Options;

namespace ICMarkets.Api.Common.BlockCypher;

public static class BlockCypherExtensions
{
    /// <summary>The BlockCypher integration shared by the slices: pacing, retry, circuit breaker and the typed client.</summary>
    public static IServiceCollection AddBlockCypher(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<BlockCypherOptions>(configuration, BlockCypherOptions.SectionName);
        services.AddValidatedOptions<CircuitBreakerOptions>(configuration, CircuitBreakerOptions.SectionName);

        // One set of pipelines and one pacer for the whole application: all chains share BlockCypher's quota.
        services.AddSingleton(sp => new BlockCypherResilience(
            sp.GetRequiredService<IOptions<CircuitBreakerOptions>>().Value,
            sp.GetRequiredService<IOptions<BlockCypherOptions>>().Value.MaxRetries,
            TimeSpan.FromMilliseconds(sp.GetRequiredService<IOptions<BlockCypherOptions>>().Value.RetryBaseDelayMs),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<BlockCypherResilience>>()));
        services.AddSingleton<RequestPacer>();
        services.AddHttpClient<IBlockCypherClient, BlockCypherClient>((sp, client) =>
        {
            var blockCypher = sp.GetRequiredService<IOptions<BlockCypherOptions>>().Value;
            client.BaseAddress = new Uri(blockCypher.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(blockCypher.TimeoutSeconds);
        });
        return services;
    }
}
