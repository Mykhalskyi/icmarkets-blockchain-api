using System.Globalization;

namespace ICMarkets.Api.Common.BlockCypher;

/// <summary>Parses the API's <c>time</c> values, which carry 8-9 fractional digits (nanoseconds).</summary>
public static class BlockCypherTime
{
    private const int TickDigits = 7;

    public static DateTime Parse(string value)
    {
        if (!TryParse(value, out var result))
            throw new BlockCypherResponseException($"Unrecognised time value '{value}'.");
        return result;
    }

    public static bool TryParse(string? value, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(value)) return false;

        // .NET keeps 100 ns ticks (7 digits); cut the surplus digits instead of failing on them.
        var dot = value.IndexOf('.');
        if (dot >= 0)
        {
            var end = dot + 1;
            while (end < value.Length && char.IsDigit(value[end])) end++;
            if (end - dot - 1 > TickDigits)
                value = string.Concat(value.AsSpan(0, dot + 1 + TickDigits), value.AsSpan(end));
        }

        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            return false;

        utc = DateTime.SpecifyKind(parsed.UtcDateTime, DateTimeKind.Utc);
        return true;
    }
}
