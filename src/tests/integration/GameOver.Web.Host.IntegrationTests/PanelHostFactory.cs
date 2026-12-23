using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GameOver.Web.Host.IntegrationTests;

internal sealed class PanelHostFactory : WebApplicationFactory<Program>
{
    // WebApplicationFactory defaults to Development, where the host reads the developer's user secrets (ADR-0019).
    private const string EnvironmentName = "Testing";

    public PanelHostFactory()
    {
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment(EnvironmentName);
        // Static web assets are served from the build output only in Development or a published app.
        builder.UseStaticWebAssets();
    }
}
