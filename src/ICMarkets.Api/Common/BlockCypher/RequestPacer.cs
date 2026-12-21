using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>Spreads outgoing requests so that no more than the configured number start per second.</summary>
public sealed class RequestPacer : IDisposable
{
    private readonly SlidingWindowRateLimiter _limiter;

    public RequestPacer(IOptions<BlockCypherOptions> options)
    {
        _limiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, options.Value.RequestsPerSecond),
            Window = TimeSpan.FromSeconds(1),
            SegmentsPerWindow = 10,
            QueueLimit = 1000,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true
        });
    }

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        using var lease = await _limiter.AcquireAsync(1, cancellationToken);
        if (!lease.IsAcquired) throw new InvalidOperationException("Request pacer rejected the request.");
    }

    public void Dispose() => _limiter.Dispose();
}
