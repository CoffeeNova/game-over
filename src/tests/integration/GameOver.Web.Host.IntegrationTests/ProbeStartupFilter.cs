using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Web.Host.IntegrationTests;

// Maps test endpoints behind the host's own pipeline. Their paths need a file extension: the panel's page answers
// every other path that the host does not know.
internal sealed class ProbeStartupFilter : IStartupFilter
{
    private readonly Action<IEndpointRouteBuilder> _map;

    public ProbeStartupFilter(Action<IEndpointRouteBuilder> map)
    {
        _map = map;
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            next(app);
            app.UseRouting();
            app.UseEndpoints(_map);
        };
}
