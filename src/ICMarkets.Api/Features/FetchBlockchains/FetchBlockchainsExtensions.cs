using ICMarkets.Api.Common.Messaging;

namespace ICMarkets.Api.Features.FetchBlockchains;

public static class FetchBlockchainsExtensions
{
    public static IServiceCollection AddFetchBlockchains(this IServiceCollection services) =>
        services.AddScoped<ICommandHandler<FetchBlockchainsCommand, FetchCycleResult>, FetchBlockchainsHandler>();
}
