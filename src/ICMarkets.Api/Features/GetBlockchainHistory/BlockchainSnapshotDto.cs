using System.Linq.Expressions;
using ICMarkets.Api.Common.Persistence;

namespace ICMarkets.Api.Features.GetBlockchainHistory;

/// <summary>Fees per kilobyte (BTC, LTC, DASH).</summary>
public sealed record FeesPerKbDto(long High, long Medium, long Low);

/// <summary>Gas prices and fees (ETH).</summary>
public sealed record EthereumFeesDto(
    long HighGasPrice, long MediumGasPrice, long LowGasPrice,
    long HighPriorityFee, long MediumPriorityFee, long LowPriorityFee,
    long BaseFee);

/// <summary>One stored snapshot of a blockchain.</summary>
public sealed record BlockchainSnapshotDto
{
    public long Id { get; init; }
    public required string ChainKey { get; init; }
    public required string Name { get; init; }
    public long Height { get; init; }
    public required string Hash { get; init; }

    /// <summary>The <c>time</c> field reported by BlockCypher (UTC).</summary>
    public DateTime Time { get; init; }

    public required string LatestUrl { get; init; }
    public required string PreviousHash { get; init; }
    public required string PreviousUrl { get; init; }
    public int PeerCount { get; init; }
    public int UnconfirmedCount { get; init; }
    public long? LastForkHeight { get; init; }
    public string? LastForkHash { get; init; }

    /// <summary>Set for BTC, LTC and DASH snapshots; null for ETH.</summary>
    public FeesPerKbDto? FeesPerKb { get; init; }

    /// <summary>Set for ETH snapshots; null for the other chains.</summary>
    public EthereumFeesDto? Ethereum { get; init; }

    /// <summary>UTC time at which the request to BlockCypher was made.</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>
    /// The read side of the slice: entity to response. Written as an expression so that the database selects
    /// only the columns the response needs (not the stored <c>RawJson</c>).
    /// </summary>
    public static readonly Expression<Func<BlockchainSnapshot, BlockchainSnapshotDto>> Projection = s => new BlockchainSnapshotDto
    {
        Id = s.Id,
        ChainKey = s.ChainKey,
        Name = s.Name,
        Height = s.Height,
        Hash = s.Hash,
        Time = s.Time,
        LatestUrl = s.LatestUrl,
        PreviousHash = s.PreviousHash,
        PreviousUrl = s.PreviousUrl,
        PeerCount = s.PeerCount,
        UnconfirmedCount = s.UnconfirmedCount,
        LastForkHeight = s.LastForkHeight,
        LastForkHash = s.LastForkHash,
        CreatedAt = s.CreatedAt,
        FeesPerKb = s.FeesPerKb == null ? null : new FeesPerKbDto(s.FeesPerKb.High, s.FeesPerKb.Medium, s.FeesPerKb.Low),
        Ethereum = s.Ethereum == null
            ? null
            : new EthereumFeesDto(
                s.Ethereum.HighGasPrice, s.Ethereum.MediumGasPrice, s.Ethereum.LowGasPrice,
                s.Ethereum.HighPriorityFee, s.Ethereum.MediumPriorityFee, s.Ethereum.LowPriorityFee,
                s.Ethereum.BaseFee)
    };

    private static readonly Func<BlockchainSnapshot, BlockchainSnapshotDto> Map = Projection.Compile();

    public static BlockchainSnapshotDto From(BlockchainSnapshot snapshot) => Map(snapshot);

    /// <summary>Where the history continues after this snapshot.</summary>
    public HistoryCursor ToCursor() => new(CreatedAt, Id);
}

/// <summary>One page of the history. <paramref name="NextCursor"/> is null on the last page.</summary>
public sealed record HistoryPage(IReadOnlyList<BlockchainSnapshotDto> Items, string? NextCursor);
