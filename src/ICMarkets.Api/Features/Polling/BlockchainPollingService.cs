using ICMarkets.Api.Common.Messaging;
using ICMarkets.Api.Features.FetchBlockchains;
using ICMarkets.Api.Features.Polling;
using ICMarkets.Api.Common.Chains;
using Microsoft.Extensions.Options;

namespace ICMarkets.Api.Features.Polling;

/// <summary>
/// Collects the state of every chain in the background. Each chain has its own polling loop, so a slow or failing chain
/// never delays the others: its snapshot is saved as soon as it arrives. A chain that fails is retried after a pause
/// that doubles with every failure (see <see cref="PollingSchedule"/>); a success resets it.
/// </summary>
public sealed class BlockchainPollingService(
    IServiceScopeFactory scopeFactory,
    IOptions<PollingOptions> options,
    TimeProvider timeProvider,
    ILogger<BlockchainPollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Background collection is disabled (Polling:Enabled=false)");
            return;
        }

        var policy = options.Value.ToPolicy();
        try
        {
            await Task.WhenAll(SupportedChains.All.Select(chain => PollChainAsync(chain, policy, stoppingToken)));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // the application is shutting down
        }
    }

    private async Task PollChainAsync(ChainDefinition chain, PollingPolicy policy, CancellationToken cancellationToken)
    {
        var schedule = new PollingSchedule(policy, [chain], timeProvider.GetUtcNow());
        while (!cancellationToken.IsCancellationRequested)
        {
            var outcomes = await FetchAsync([chain], cancellationToken);

            var now = timeProvider.GetUtcNow();
            schedule.Apply(outcomes, now);
            Log(outcomes, schedule, now);

            await WaitUntilNextChainIsDueAsync(schedule, cancellationToken);
        }
    }

    /// <summary>Runs the fetch command in its own scope. An unexpected error counts as a failure of every requested chain.</summary>
    private async Task<IReadOnlyList<ChainFetchOutcome>> FetchAsync(IReadOnlyList<ChainDefinition> chains, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<FetchBlockchainsCommand, FetchCycleResult>>();
            var result = await handler.HandleAsync(new FetchBlockchainsCommand(chains), cancellationToken);
            return result.Outcomes;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Collection failed");
            return chains.Select(chain => new ChainFetchOutcome(chain.Key, FetchStatus.Failed, ex.Message)).ToList();
        }
    }

    private async Task WaitUntilNextChainIsDueAsync(PollingSchedule schedule, CancellationToken cancellationToken)
    {
        var wait = schedule.TimeUntilNextDue(timeProvider.GetUtcNow());
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, timeProvider, cancellationToken);
        else
            await Task.Yield();
    }

    private void Log(IReadOnlyList<ChainFetchOutcome> outcomes, PollingSchedule schedule, DateTimeOffset now)
    {
        foreach (var outcome in outcomes.Where(o => o.Status is not (FetchStatus.Stored or FetchStatus.Unchanged)))
        {
            var nextAttemptIn = schedule.NextDueOf(outcome.ChainKey) - now;
            switch (outcome.Status)
            {
                case FetchStatus.CircuitOpen:
                    logger.LogDebug("{Chain}: circuit open, next attempt in {Delay}", outcome.ChainKey, nextAttemptIn);
                    break;
                case FetchStatus.RateLimited:
                    logger.LogWarning("{Chain}: rate limited (HTTP 429); next attempt in {Delay}", outcome.ChainKey, nextAttemptIn);
                    break;
                default:
                    logger.LogWarning("{Chain}: failed ({Error}); failure #{Failures}, next attempt in {Delay}",
                        outcome.ChainKey, outcome.Error, schedule.FailuresOf(outcome.ChainKey), nextAttemptIn);
                    break;
            }
        }

        foreach (var outcome in outcomes.Where(o => o.Status is FetchStatus.Stored or FetchStatus.Unchanged))
            logger.LogDebug("{Chain}: {Result}", outcome.ChainKey, outcome.Status == FetchStatus.Stored ? "stored" : "unchanged since the last response");
    }
}
