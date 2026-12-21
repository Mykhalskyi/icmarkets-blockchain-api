using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ICMarkets.Api.Common.Persistence;

/// <summary>Stores values as UTC and returns them with <see cref="DateTimeKind.Utc"/>.</summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
