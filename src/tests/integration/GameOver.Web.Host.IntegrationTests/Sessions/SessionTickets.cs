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
    public static AuthenticationTicket Read(PanelTestHost host, PanelBrowser browser) =>
        Format(host).Unprotect(CookieValue(browser)).ShouldNotBeNull();

    public static string Subject(PanelTestHost host, PanelBrowser browser) =>
        Read(host, browser).Principal.FindFirst("sub").ShouldNotBeNull().Value;

    public static string Token(PanelTestHost host, PanelBrowser browser, string name) =>
        Read(host, browser).Properties.GetTokenValue(name).ShouldNotBeNull();

    // A cookie with this ticket, as the host itself would write it.
    public static Dictionary<string, string> Cookie(PanelTestHost host, AuthenticationTicket ticket) =>
        new() { [PanelTestHost.SessionCookie] = Format(host).Protect(ticket) };

    private static ISecureDataFormat<AuthenticationTicket> Format(PanelTestHost host) =>
        host
            .Factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get("Cookie")
            .TicketDataFormat;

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
