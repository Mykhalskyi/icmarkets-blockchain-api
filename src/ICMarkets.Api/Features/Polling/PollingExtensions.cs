using ICMarkets.Api.Common;

namespace ICMarkets.Api.Features.Polling;

public static class PollingExtensions
{
    /// <summary>The background polling of all chains.</summary>
    public static IServiceCollection AddPolling(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<PollingOptions>(configuration, PollingOptions.SectionName);
        return services.AddHostedService<BlockchainPollingService>();
    }
}
