namespace ICMarkets.Api.Common;

public static class OptionsExtensions
{
    /// <summary>Binds a configuration section; an invalid value stops the application at startup instead of failing later.</summary>
    public static IServiceCollection AddValidatedOptions<TOptions>(
        this IServiceCollection services, IConfiguration configuration, string section) where TOptions : class
    {
        services.AddOptions<TOptions>().Bind(configuration.GetSection(section)).ValidateDataAnnotations().ValidateOnStart();
        return services;
    }
}
