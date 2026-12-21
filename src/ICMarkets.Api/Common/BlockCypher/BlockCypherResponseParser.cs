using System.Text.Json;
using ICMarkets.Api.Common.BlockCypher;

namespace ICMarkets.Api.Common.BlockCypher;

public static class BlockCypherResponseParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    /// <summary>Parses a chain endpoint body and keeps the original text.</summary>
    public static BlockCypherChainData Parse(string json)
    {
        try
        {
            var body = JsonSerializer.Deserialize<BlockCypherChainResponse>(json, JsonOptions)
                       ?? throw new BlockCypherResponseException("Empty response body.");
            return new BlockCypherChainData(json, body);
        }
        catch (JsonException ex)
        {
            throw new BlockCypherResponseException("Response is not valid JSON.", ex);
        }
    }
}
