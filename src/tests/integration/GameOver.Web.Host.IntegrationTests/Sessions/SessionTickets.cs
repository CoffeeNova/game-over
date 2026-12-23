using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.IntegrationTests.Sessions;

internal static class SessionTickets
{
    private const string ChunkedPrefix = "chunks-";

    // Decrypts the browser's session cookie with the host's own keys.
    public static AuthenticationTicket Read(PanelTestHost host, PanelBrowser browser)
    {
        var options = host.Factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();
        return options.Get("Cookie").TicketDataFormat.Unprotect(CookieValue(browser)).ShouldNotBeNull();
    }

    // ASP.NET Core splits a long cookie: the main one says "chunks-<n>", the parts have the suffix C1 to C<n>.
    private static string CookieValue(PanelBrowser browser)
    {
        var main = browser.Cookies[PanelTestHost.SessionCookie];
        if (!main.StartsWith(ChunkedPrefix, StringComparison.Ordinal))
            return main;

        var count = int.Parse(main[ChunkedPrefix.Length..], CultureInfo.InvariantCulture);
        return string.Concat(
            Enumerable.Range(1, count).Select(part => browser.Cookies[$"{PanelTestHost.SessionCookie}C{part}"])
        );
    }
}
