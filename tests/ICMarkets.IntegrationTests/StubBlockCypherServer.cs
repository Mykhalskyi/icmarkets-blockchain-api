using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ICMarkets.IntegrationTests;

/// <summary>A local stand-in for api.blockcypher.com: serves the captured samples and can fail on demand.</summary>
public sealed class StubBlockCypherServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentDictionary<string, ConcurrentQueue<int>> _statusScripts = new();
    private readonly ConcurrentDictionary<string, string> _bodies = new();
    private readonly ConcurrentDictionary<string, TimeSpan> _delays = new();

    public string BaseUrl { get; }

    /// <summary>Path and query of every request received, e.g. <c>/v1/btc/main?token=x</c>.</summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    private StubBlockCypherServer(WebApplication app, string baseUrl)
    {
        _app = app;
        BaseUrl = baseUrl;
    }

    public int CountFor(string chainKey) => Requests.Count(r => r.StartsWith($"/v1/{chainKey}"));

    /// <summary>The next requests for the chain are answered with these status codes (then 200).</summary>
    public void Script(string chainKey, params int[] statuses) =>
        _statusScripts[chainKey] = new ConcurrentQueue<int>(statuses);

    public void ScriptAll(params int[] statuses)
    {
        foreach (var key in new[] { "eth/main", "dash/main", "btc/main", "btc/test3", "ltc/main" })
            Script(key, statuses);
    }

    /// <summary>Every request for the chain is answered only after this time.</summary>
    public void Delay(string chainKey, TimeSpan delay) => _delays[chainKey] = delay;

    public void SetBody(string chainKey, string body) => _bodies[chainKey] = body;

    public static string Sample(string chainKey) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", chainKey.Replace('/', '-') + ".json"));

    public static async Task<StubBlockCypherServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0");
        var app = builder.Build();

        StubBlockCypherServer? self = null;
        app.MapGet("/v1/{coin}/{chain}", async (HttpContext ctx, string coin, string chain) =>
        {
            var key = $"{coin}/{chain}";
            self!.Requests.Enqueue(ctx.Request.Path + ctx.Request.QueryString);

            if (self._delays.TryGetValue(key, out var delay))
                await Task.Delay(delay, ctx.RequestAborted);

            if (self._statusScripts.TryGetValue(key, out var script) && script.TryDequeue(out var status) && status != 200)
                return status == 429
                    ? Results.Text("{\"error\": \"Limits reached.\"}", "text/plain", statusCode: 429)
                    : Results.StatusCode(status);

            return Results.Text(self._bodies.TryGetValue(key, out var body) ? body : Sample(key), "application/json");
        });

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        self = new StubBlockCypherServer(app, address.TrimEnd('/'));
        return self;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
