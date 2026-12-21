using Microsoft.EntityFrameworkCore;

namespace ICMarkets.Api.Common.Persistence;

public static class PersistenceExtensions
{
    /// <summary>
    /// The database. <see cref="AppDbContext"/> is the unit of work: a slice adds what it needs and saves once.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration) =>
        services.AddDbContext<AppDbContext>(o =>
            o.UseSqlite(configuration.GetConnectionString("Default") ?? "Data Source=blockchain.db"));
}
