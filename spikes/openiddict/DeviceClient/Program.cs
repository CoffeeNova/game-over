using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Client;
using static OpenIddict.Abstractions.OpenIddictConstants;

// Pairs like the Windows service will (RFC 8628), then rotates the refresh token and replays the old one.
var issuer = new Uri(args.Length > 0 ? args[0] : "http://localhost:5200/");

var services = new ServiceCollection();
services
    .AddOpenIddict()
    .AddClient(options =>
    {
        options.AllowDeviceAuthorizationFlow().AllowRefreshTokenFlow();
        options.DisableTokenStorage();
        options.AddEphemeralEncryptionKey().AddEphemeralSigningKey();
        options.UseSystemNetHttp();
        options.AddRegistration(
            new OpenIddictClientRegistration
            {
                Issuer = issuer,
                ClientId = "windows-device",
                Scopes = { "api", Scopes.OfflineAccess },
            }
        );
    });
services.AddHttpClient();

await using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<OpenIddictClientService>();
using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(11));

var challenge = await client.ChallengeUsingDeviceAsync(new() { CancellationToken = cancellation.Token });
Console.WriteLine($"Open {challenge.VerificationUri} and enter the code {challenge.UserCode}");
Console.WriteLine($"(or open {challenge.VerificationUriComplete})");

var paired = await client.AuthenticateWithDeviceAsync(
    new()
    {
        DeviceCode = challenge.DeviceCode,
        Interval = challenge.Interval,
        Timeout = challenge.ExpiresIn,
        CancellationToken = cancellation.Token,
    }
);
Console.WriteLine("Paired. Access token expires " + paired.AccessTokenExpirationDate?.ToString("O", null));
await PrintMe(paired.AccessToken);

var rotated = await client.AuthenticateWithRefreshTokenAsync(
    new() { RefreshToken = paired.RefreshToken!, CancellationToken = cancellation.Token }
);
Console.WriteLine("Refreshed. New refresh token differs: " + (rotated.RefreshToken != paired.RefreshToken));
await PrintMe(rotated.AccessToken);

try
{
    await client.AuthenticateWithRefreshTokenAsync(
        new() { RefreshToken = paired.RefreshToken!, CancellationToken = cancellation.Token }
    );
    Console.WriteLine("Replaying the old refresh token succeeded (within the reuse leeway).");
}
catch (OpenIddictExceptions.ProtocolException exception)
{
    Console.WriteLine($"Replaying the old refresh token was rejected: {exception.Error}");
}

return;

async Task PrintMe(string accessToken)
{
    var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient();
    using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "api/me"));
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    using var response = await http.SendAsync(request, cancellation.Token);
    Console.WriteLine($"GET /api/me: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
}
