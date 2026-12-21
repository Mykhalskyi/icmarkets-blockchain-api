using ICMarkets.Api.Common.Messaging;

namespace ICMarkets.Api.Features.GetBlockchainHistory;

public static class GetBlockchainHistoryExtensions
{
    public static IServiceCollection AddGetBlockchainHistory(this IServiceCollection services) =>
        services.AddScoped<IQueryHandler<GetBlockchainHistoryQuery, HistoryPage>, GetBlockchainHistoryHandler>();
}
