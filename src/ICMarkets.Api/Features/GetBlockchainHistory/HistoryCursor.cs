using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace ICMarkets.Api.Features.GetBlockchainHistory;

/// <summary>
/// The position of a snapshot in the history order (<c>CreatedAt</c> descending, then <c>Id</c> descending).
/// Clients treat the text form as opaque and pass it back to continue after that snapshot.
/// </summary>
public readonly record struct HistoryCursor(DateTime CreatedAt, long Id)
{
    public override string ToString() =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{CreatedAt.Ticks}:{Id}")));

    public static bool TryParse(string? text, out HistoryCursor cursor)
    {
        cursor = default;
        if (string.IsNullOrEmpty(text) || !Base64Url.IsValid(text))
            return false;

        var parts = Encoding.ASCII.GetString(Base64Url.DecodeFromChars(text)).Split(':');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || ticks > DateTime.MaxValue.Ticks)
            return false;

        cursor = new HistoryCursor(new DateTime(ticks, DateTimeKind.Utc), id);
        return true;
    }
}
