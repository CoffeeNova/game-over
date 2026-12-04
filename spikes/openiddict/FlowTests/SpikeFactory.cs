using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace OpenIddictSpike.FlowTests;

public sealed class SpikeFactory : WebApplicationFactory<Program>
{
    private readonly IReadOnlyDictionary<string, string> _settings;

    public SpikeFactory(string connectionString, IReadOnlyDictionary<string, string>? settings = null)
    {
        _settings = new Dictionary<string, string>(settings ?? new Dictionary<string, string>())
        {
            ["ConnectionStrings:Spike"] = connectionString,
            ["Logging:LogLevel:Default"] = "Warning",
        };
    }

    /// <summary>A browser-like client: keeps cookies and does not follow redirects, so each hop can be asserted.</summary>
    public HttpClient CreateBrowser() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);
    }
}
