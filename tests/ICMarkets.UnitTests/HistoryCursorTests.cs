using ICMarkets.Api.Features.GetBlockchainHistory;

namespace ICMarkets.UnitTests;

public class HistoryCursorTests
{
    [Fact]
    public void A_cursor_survives_its_text_form_with_full_tick_precision()
    {
        var cursor = new HistoryCursor(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc).AddTicks(1234567), 42);

        Assert.True(HistoryCursor.TryParse(cursor.ToString(), out var parsed));
        Assert.Equal(cursor, parsed);
        Assert.Equal(DateTimeKind.Utc, parsed.CreatedAt.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a cursor")]
    [InlineData("AAAA")]
    public void Garbage_is_not_a_cursor(string? text) =>
        Assert.False(HistoryCursor.TryParse(text, out _));

    [Fact]
    public void A_time_beyond_the_calendar_is_not_a_cursor() =>
        Assert.False(HistoryCursor.TryParse(
            System.Buffers.Text.Base64Url.EncodeToString("3155378976000000000:1"u8), out _));
}
