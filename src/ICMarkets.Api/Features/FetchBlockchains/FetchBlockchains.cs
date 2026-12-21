using ICMarkets.Api.Common.Messaging;
using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Chains;
using ICMarkets.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ICMarkets.Api.Features.FetchBlockchains;

/// <summary>Requests the current state of the given chains and stores every response that differs from the last stored one.</summary>
public sealed record FetchBlockchainsCommand(IReadOnlyList<ChainDefinition> Chains);

public sealed class FetchBlockchainsHandler(
    IBlockCypherClient client,
    AppDbContext db,
    TimeProvider timeProvider,
    ILogger<FetchBlockchainsHandler> logger)
    : ICommandHandler<FetchBlockchainsCommand, FetchCycleResult>
{
    public async Task<FetchCycleResult> HandleAsync(FetchBlockchainsCommand command, CancellationToken cancellationToken)
    {
        // Chains are requested in parallel; the client paces the HTTP calls and consults the circuit breaker.
        var fetched = await Task.WhenAll(command.Chains.Select(chain => FetchOneAsync(chain, cancellationToken)));

        // The DbContext is the unit of work: everything new in this cycle is saved in one transaction.
        var outcomes = new List<ChainFetchOutcome>();
        var changed = new List<BlockchainSnapshot>();
        foreach (var (outcome, snapshot) in fetched)
        {
            if (snapshot is null)
                outcomes.Add(outcome);
            else if (await IsLastStoredResponseAsync(snapshot, cancellationToken))
                outcomes.Add(outcome with { Status = FetchStatus.Unchanged });
            else
            {
                outcomes.Add(outcome);
                changed.Add(snapshot);
            }
        }

        if (changed.Count > 0)
        {
            db.Snapshots.AddRange(changed);
            await db.SaveChangesAsync(cancellationToken);
        }

        return new FetchCycleResult(outcomes);
    }

    /// <summary>
    /// True when BlockCypher returned exactly what is already the newest stored response of the chain.
    /// The whole body is compared, because even within one block the mempool size, the peer count and the fees keep changing.
    /// </summary>
    private async Task<bool> IsLastStoredResponseAsync(BlockchainSnapshot snapshot, CancellationToken cancellationToken)
    {
        var lastRawJson = await db.Snapshots.AsNoTracking()
            .Where(s => s.ChainKey == snapshot.ChainKey)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .Select(s => s.RawJson)
            .FirstOrDefaultAsync(cancellationToken);
        return lastRawJson == snapshot.RawJson;
    }

    private async Task<(ChainFetchOutcome Outcome, BlockchainSnapshot? Snapshot)> FetchOneAsync(
        ChainDefinition chain, CancellationToken cancellationToken)
    {
        try
        {
            // CreatedAt is the moment the request is made.
            var requestedAt = timeProvider.GetUtcNow().UtcDateTime;
            var data = await client.GetChainAsync(chain, cancellationToken);
            var snapshot = SnapshotFactory.ToEntity(chain, data, requestedAt);
            return (new ChainFetchOutcome(chain.Key, FetchStatus.Stored), snapshot);
        }
        catch (BlockCypherCircuitOpenException ex)
        {
            return (new ChainFetchOutcome(chain.Key, FetchStatus.CircuitOpen, ex.Message, ex.RetryAfter), null);
        }
        catch (BlockCypherRateLimitedException ex)
        {
            logger.LogWarning("Rate limited while fetching {Chain}", chain.Key);
            return (new ChainFetchOutcome(chain.Key, FetchStatus.RateLimited, ex.Message), null);
        }
        catch (BlockCypherException ex)
        {
            logger.LogWarning(ex, "Fetching {Chain} failed", chain.Key);
            return (new ChainFetchOutcome(chain.Key, FetchStatus.Failed, ex.Message), null);
        }
    }
}
