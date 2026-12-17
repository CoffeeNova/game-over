using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace GameOver.Host.IntegrationTests.RateLimiting;

internal sealed class RemoteAddressStartupFilter : IStartupFilter
{
    public const string Header = "X-Test-Remote-Ip";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            app.Use(OverrideRemoteAddress);
            next(app);
        };

    private static Task OverrideRemoteAddress(HttpContext context, RequestDelegate next)
    {
        if (context.Request.Headers.TryGetValue(Header, out var address))
            context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
        return next(context);
    }
}
