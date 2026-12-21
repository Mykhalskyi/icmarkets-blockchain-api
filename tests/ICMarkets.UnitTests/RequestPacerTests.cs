using System.Diagnostics;
using ICMarkets.Api.Common.BlockCypher;
using Microsoft.Extensions.Options;

namespace ICMarkets.UnitTests;

public class RequestPacerTests
{
    [Fact]
    public async Task Never_lets_more_than_the_configured_number_of_requests_start_per_second()
    {
        using var pacer = new RequestPacer(Options.Create(new BlockCypherOptions { RequestsPerSecond = 3 }));
        var started = new List<long>();
        var clock = Stopwatch.StartNew();

        // five chains at once, as in one collection cycle
        await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            await pacer.WaitAsync(CancellationToken.None);
            lock (started) started.Add(clock.ElapsedMilliseconds);
        }));

        started.Sort();
        Assert.Equal(5, started.Count);
        Assert.True(started[2] < 400, $"first three should start immediately: {string.Join(",", started)}");
        Assert.True(started[3] >= 800, $"fourth must wait for the window: {string.Join(",", started)}");
    }
}
