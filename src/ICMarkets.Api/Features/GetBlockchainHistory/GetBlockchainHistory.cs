using ICMarkets.Api.Common.Messaging;
using ICMarkets.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ICMarkets.Api.Features.GetBlockchainHistory;

/// <summary>Up to <paramref name="Limit"/> stored snapshots of one chain, newest first, continuing after <paramref name="After"/>.</summary>
public sealed record GetBlockchainHistoryQuery(string ChainKey, int Limit, HistoryCursor? After = null);

public sealed class GetBlockchainHistoryHandler(AppDbContext db)
    : IQueryHandler<GetBlockchainHistoryQuery, HistoryPage>
{
    public async Task<HistoryPage> HandleAsync(GetBlockchainHistoryQuery query, CancellationToken cancellationToken)
    {
        var snapshots = db.Snapshots.AsNoTracking().Where(s => s.ChainKey == query.ChainKey);

        if (query.After is { } after)
        {
            // Keyset paging: continue after a known position instead of skipping rows, so deep pages are as fast as the first.
            // "CreatedAt <= x" lets SQLite narrow the index range; the second condition drops the rows already returned.
            snapshots = snapshots.Where(s => s.CreatedAt <= after.CreatedAt
                                             && (s.CreatedAt < after.CreatedAt || s.Id < after.Id));
        }

        // One row more than asked tells whether another page exists, without counting the whole history.
        var rows = await snapshots
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.Id)   // snapshots with the same timestamp keep a stable order
            .Take(query.Limit + 1)
            .Select(BlockchainSnapshotDto.Projection)
            .ToListAsync(cancellationToken);

        var items = rows.Take(query.Limit).ToList();
        var nextCursor = rows.Count > query.Limit ? items[^1].ToCursor().ToString() : null;
        return new HistoryPage(items, nextCursor);
    }
}
