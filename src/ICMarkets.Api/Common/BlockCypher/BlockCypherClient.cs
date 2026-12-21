using System.Net;
using ICMarkets.Api.Common.BlockCypher;
using ICMarkets.Api.Common.Chains;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;

namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>
/// Reads the state of a chain from BlockCypher. A request travels through the resilience pipelines
/// (see <see cref="BlockCypherResilience"/>); this class only turns HTTP answers into results or typed failures.
/// </summary>
public sealed class BlockCypherClient(
    HttpClient http,
    IOptions<BlockCypherOptions> options,
    RequestPacer pacer,
    BlockCypherResilience resilience) : IBlockCypherClient
{
    public async Task<BlockCypherChainData> GetChainAsync(ChainDefinition chain, CancellationToken cancellationToken)
    {
        try
        {
            return await resilience.Retry.ExecuteAsync(ct => PacedAttemptAsync(chain, ct), cancellationToken);
        }
        catch (BrokenCircuitException ex)
        {
            throw new BlockCypherCircuitOpenException(ex.RetryAfter ?? TimeSpan.FromSeconds(1));
        }
        catch (TransientUpstreamException ex)   // retries exhausted
        {
            throw new BlockCypherException(ex.Message, ex.InnerException);
        }
    }

    private async ValueTask<BlockCypherChainData> PacedAttemptAsync(ChainDefinition chain, CancellationToken cancellationToken)
    {
        // The pacer comes first, so a circuit that opened while the request was waiting is respected.
        await pacer.WaitAsync(cancellationToken);
        return await resilience.Breaker.ExecuteAsync(ct => AttemptAsync(chain, ct), cancellationToken);
    }

    private async ValueTask<BlockCypherChainData> AttemptAsync(ChainDefinition chain, CancellationToken cancellationToken)
    {
        var body = await GetBodyAsync(chain, cancellationToken);
        return BlockCypherResponseParser.Parse(body);
    }

    /// <summary>One HTTP call. Answers other than 200 become the exception that tells what to do about them.</summary>
    private async Task<string> GetBodyAsync(ChainDefinition chain, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(RequestPath(chain), cancellationToken);
            var status = (int)response.StatusCode;

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new BlockCypherRateLimitedException();   // opens the circuit
            if (status >= 500)
                throw new TransientUpstreamException($"BlockCypher answered HTTP {status} for {chain.Key}.");   // retried
            if (!response.IsSuccessStatusCode)
                throw new BlockCypherException($"BlockCypher answered HTTP {status} for {chain.Key}.");   // our request is wrong: neither retried nor counted

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new TransientUpstreamException($"Request for {chain.Key} failed ({ex.GetType().Name}).", ex);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)   // HttpClient timeout
        {
            throw new TransientUpstreamException($"Request for {chain.Key} timed out.");
        }
    }

    private string RequestPath(ChainDefinition chain) =>
        string.IsNullOrWhiteSpace(options.Value.Token)
            ? chain.Key
            : $"{chain.Key}?token={Uri.EscapeDataString(options.Value.Token)}";
}
