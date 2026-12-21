using System.Reflection;
using System.Text.Json.Serialization;
using ICMarkets.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ICMarkets.Api;

/// <summary>Start-up of the web application, in the order in which <c>Program</c> uses it.</summary>
public static class ApiExtensions
{
    /// <summary>Controllers, error format, Swagger, health checks and CORS.</summary>
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers()
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddProblemDetails();

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new() { Title = "Blockchain history API", Version = "v1" });
            o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml"));
        });

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");
        services.AddReadOnlyCors(configuration);
        return services;
    }

    /// <summary>Applies the migrations, so that a fresh database (also in Docker) works at once.</summary>
    public static async Task MigrateDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    public static WebApplication UseApi(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseCors();

        // Swagger stays on in every environment so that it also works in the Docker container.
        app.UseSwagger();
        app.UseSwaggerUI();
        app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

        app.MapHealthChecks("/health");
        app.MapControllers();
        return app;
    }

    /// <summary>
    /// Basic CORS policy: read-only access. Origins come from configuration (<c>Cors:AllowedOrigins</c>);
    /// none configured = any origin.
    /// </summary>
    private static IServiceCollection AddReadOnlyCors(this IServiceCollection services, IConfiguration configuration) =>
        services.AddCors(cors => cors.AddDefaultPolicy(policy =>
        {
            var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
            if (origins.Length == 0)
                policy.AllowAnyOrigin();
            else
                policy.WithOrigins(origins);
            policy.WithMethods("GET").AllowAnyHeader();
        }));
}
