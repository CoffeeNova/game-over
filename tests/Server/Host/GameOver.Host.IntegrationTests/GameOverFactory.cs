using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

public sealed class GameOverFactory : WebApplicationFactory<Program>
{
    private readonly string? _connectionString;
    private readonly Action<IServiceCollection>? _configureServices;

    public GameOverFactory(string? connectionString, Action<IServiceCollection>? configureServices = null)
    {
        _connectionString = connectionString;
        _configureServices = configureServices;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (_connectionString is not null)
        {
            builder.ConfigureAppConfiguration(configuration =>
                configuration.AddInMemoryCollection([new("Database:ConnectionString", _connectionString)])
            );
        }

        if (_configureServices is not null)
            builder.ConfigureTestServices(_configureServices);
    }
}
