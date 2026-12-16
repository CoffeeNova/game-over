using GameOver.Families.Api.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;

namespace GameOver.Host.IntegrationTests;

// Maps test endpoints after the host's own pipeline, behind routing and authorization.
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
            app.UseAuthorization();
            app.UseFamilyScope();
            app.UseRateLimiter();
            app.UseEndpoints(_map);
        };
}
