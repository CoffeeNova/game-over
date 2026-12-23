using GameOver.Server.E2ETests.Settings;
using Microsoft.Extensions.Configuration;

namespace GameOver.Server.E2ETests.Scenarios;

internal static class StackProbe
{
    private const string Guide = "See docs/operations/local-development.md.";

    public static async Task<string?> FindUnavailableReason(
        IConfiguration configuration,
        HttpClient http,
        CancellationToken cancellationToken
    )
    {
        var missing = E2ESettings.FindMissingKeys(configuration);
        if (missing.Count > 0)
            return $"Missing settings: {string.Join(", ", missing)}. {Guide}";
        var settings = E2ESettings.Read(configuration);
        var discovery = new Uri(settings.Authority, "/.well-known/openid-configuration");
        var mailpit = new Uri(settings.MailpitBaseUrl, "/api/v1/info");
        var api = new Uri(settings.ApiBaseUrl, "/health/ready");
        return await Unavailable(discovery, http, cancellationToken)
            ?? await Unavailable(mailpit, http, cancellationToken)
            ?? await Unavailable(api, http, cancellationToken);
    }

    private static async Task<string?> Unavailable(Uri uri, HttpClient http, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var response = await http.GetAsync(uri, timeout.Token);
            return response.IsSuccessStatusCode
                ? null
                : $"Unavailable: {uri} (HTTP {(int)response.StatusCode}). {Guide}";
        }
        catch (HttpRequestException exception)
        {
            return $"Unavailable: {uri} ({exception.Message}). {Guide}";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return $"Unavailable: {uri} (timeout). {Guide}";
        }
    }
}
