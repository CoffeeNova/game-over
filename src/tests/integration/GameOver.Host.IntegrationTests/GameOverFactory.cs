using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

public sealed class GameOverFactory : WebApplicationFactory<Program>
{
    // WebApplicationFactory defaults to Development, where the host reads the developer's user secrets (ADR-0019).
    private const string DefaultEnvironment = "Testing";

    private readonly string? _connectionString;
    private readonly Action<IServiceCollection>? _configureServices;
    private readonly IReadOnlyDictionary<string, string?>? _settings;
    private readonly string _environmentName;

    public GameOverFactory(
        string? connectionString,
        Action<IServiceCollection>? configureServices = null,
        IReadOnlyDictionary<string, string?>? settings = null,
        string environmentName = DefaultEnvironment
    )
    {
        _connectionString = connectionString;
        _configureServices = configureServices;
        _settings = settings;
        _environmentName = environmentName;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ConfigureEnvironment(builder);
        if (_connectionString is not null)
        {
            builder.ConfigureAppConfiguration(configuration =>
                configuration.AddInMemoryCollection([new("Database:ConnectionString", _connectionString)])
            );
        }

        if (_settings is not null)
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(_settings));

        if (_configureServices is not null)
            builder.ConfigureTestServices(_configureServices);
    }

    private void ConfigureEnvironment(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);
        // Development turns these on by default; keep them outside Development so tests still catch DI mistakes.
        builder.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });
    }
}
