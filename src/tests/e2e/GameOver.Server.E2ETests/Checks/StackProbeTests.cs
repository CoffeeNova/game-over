using System.Net;
using GameOver.Server.E2ETests.Scenarios;
using Microsoft.Extensions.Configuration;

namespace GameOver.Server.E2ETests.Checks;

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
        using var http = new HttpClient(new ProbeHandler(unavailablePort: 8025));

        // Act
        var reason = await StackProbe.FindUnavailableReason(Configuration(Values()), http, CancellationToken.None);

        // Assert
        reason.ShouldNotBeNull().ShouldContain("http://localhost:8025");
    }

    [Test]
    public async Task FindUnavailableReason_NamesApi_WhenApiIsNotReady()
    {
        // Arrange
        using var http = new HttpClient(new ProbeHandler(unavailablePort: 5081));

        // Act
        var reason = await StackProbe.FindUnavailableReason(Configuration(Values()), http, CancellationToken.None);

        // Assert
        reason.ShouldNotBeNull().ShouldContain("http://localhost:5081/health/ready");
    }

    [Test]
    public async Task FindUnavailableReason_ReturnsNull_WhenServicesAreAvailable()
    {
        // Arrange
        using var http = new HttpClient(new ProbeHandler());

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
        private readonly int? _unavailablePort;

        public ProbeHandler(int? unavailablePort = null)
        {
            _unavailablePort = unavailablePort;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(
                    request.RequestUri!.Port == _unavailablePort ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK
                )
            );
    }
}
