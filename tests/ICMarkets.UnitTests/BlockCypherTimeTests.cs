using ICMarkets.Api.Common.BlockCypher;

namespace ICMarkets.UnitTests;

public class BlockCypherTimeTests
{
    [Theory]
    [InlineData("2026-12-14T16:48:15.138784559Z", 16, 48, 15, 1387845)]   // 9 digits (most chains)
    [InlineData("2026-12-14T16:43:58.90264992Z", 16, 43, 58, 9026499)]    // 8 digits (seen on btc/main)
    [InlineData("2026-12-14T16:43:58.9026499Z", 16, 43, 58, 9026499)]     // 7 digits: exactly one tick resolution
    [InlineData("2026-12-14T16:43:58Z", 16, 43, 58, 0)]                   // no fraction
    public void Parses_all_fraction_lengths_as_utc(string text, int h, int m, int s, long fractionTicks)
    {
        var parsed = BlockCypherTime.Parse(text);

        Assert.Equal(DateTimeKind.Utc, parsed.Kind);
        Assert.Equal(new DateTime(2026, 12, 14, h, m, s, DateTimeKind.Utc).AddTicks(fractionTicks), parsed);
    }

    [Fact]
    public void Converts_offsets_to_utc()
    {
        var parsed = BlockCypherTime.Parse("2026-12-14T18:00:00.123456789+02:00");
        Assert.Equal(new DateTime(2026, 12, 14, 16, 0, 0, DateTimeKind.Utc).AddTicks(1234567), parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("yesterday")]
    public void Rejects_garbage(string text)
    {
        Assert.False(BlockCypherTime.TryParse(text, out _));
        Assert.Throws<BlockCypherResponseException>(() => BlockCypherTime.Parse(text));
    }
}
