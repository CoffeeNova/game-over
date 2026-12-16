using System.Net;
using GameOver.IdentityProvider.E2ETests.Scenarios;
using Microsoft.Extensions.Configuration;

namespace GameOver.IdentityProvider.E2ETests.Checks;

public sealed class StackProbeTests
{
    [Test]
    public async Task FindUnavailableReason_NamesMissingSettings_WhenClientSecretIsMissing()
    {
        // Arrange
        var values = Values();
        values.Remove("Oidc:ClientSecret");

        // Act
        var reason = await StackProbe.FindUnavailableReason(
            Configuration(values),
            new HttpClient(),
            CancellationToken.None
        );

        // Assert
        reason.ShouldNotBeNull().ShouldContain("Oidc:ClientSecret");
    }

    [Test]
    public async Task FindUnavailableReason_NamesMailpit_WhenMailpitIsUnreachable()
    {
        // Arrange
        using var http = new HttpClient(new ProbeHandler());

        // Act
        var reason = await StackProbe.FindUnavailableReason(Configuration(Values()), http, CancellationToken.None);

        // Assert
        reason.ShouldNotBeNull().ShouldContain("http://localhost:8025");
    }

    [Test]
    public async Task FindUnavailableReason_ReturnsNull_WhenServicesAreAvailable()
    {
        // Arrange
        using var http = new HttpClient(new ProbeHandler(HttpStatusCode.OK));

        // Act
        var reason = await StackProbe.FindUnavailableReason(Configuration(Values()), http, CancellationToken.None);

        // Assert
        reason.ShouldBeNull();
    }

    private static Dictionary<string, string?> Values() =>
        new()
        {
            ["Oidc:ClientId"] = "client",
            ["Oidc:ClientSecret"] = "secret",
            ["Oidc:Audience"] = "project",
        };

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private sealed class ProbeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _mailpitStatus;

        public ProbeHandler(HttpStatusCode mailpitStatus = HttpStatusCode.ServiceUnavailable)
        {
            _mailpitStatus = mailpitStatus;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(request.RequestUri!.Port == 8025 ? _mailpitStatus : HttpStatusCode.OK)
            );
    }
}
