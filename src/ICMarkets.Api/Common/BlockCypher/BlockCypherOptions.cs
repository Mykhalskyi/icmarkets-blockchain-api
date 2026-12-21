using System.ComponentModel.DataAnnotations;

namespace ICMarkets.Api.Common.BlockCypher;

public sealed class BlockCypherOptions
{
    public const string SectionName = "BlockCypher";

    [Required, Url]
    public string BaseUrl { get; set; } = "https://api.blockcypher.com/v1";

    /// <summary>Optional API token (set through user-secrets or the BlockCypher__Token environment variable).</summary>
    public string? Token { get; set; }

    /// <summary>Request pacing; BlockCypher documents 3 requests per second.</summary>
    [Range(1, 1000)]
    public int RequestsPerSecond { get; set; } = 3;

    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>Retries for timeouts and 5xx answers. HTTP 429 is never retried here.</summary>
    [Range(0, 10)]
    public int MaxRetries { get; set; } = 2;

    [Range(0, 60_000)]
    public int RetryBaseDelayMs { get; set; } = 1000;
}
