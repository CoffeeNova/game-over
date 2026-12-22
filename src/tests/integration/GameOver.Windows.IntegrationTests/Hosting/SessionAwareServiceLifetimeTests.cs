using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.IntegrationTests.Hosting;

// OnSessionChange runs only under the service control manager: the manual checklist covers it.
public class SessionAwareServiceLifetimeTests
{
    [Test]
    public void Constructor_AcceptsSessionChanges_WhenLifetimeIsCreated()
    {
        // Act
        using var lifetime = Create();

        // Assert
        lifetime.CanHandleSessionChangeEvent.ShouldBeTrue();
        lifetime.CanShutdown.ShouldBeTrue();
    }

    private static SessionAwareServiceLifetime Create() =>
        new(
            Substitute.For<IHostEnvironment>(),
            Substitute.For<IHostApplicationLifetime>(),
            NullLoggerFactory.Instance,
            Options.Create(new HostOptions()),
            Options.Create(new WindowsServiceLifetimeOptions { ServiceName = "GameOver" }),
            Substitute.For<ISessionTracker>()
        );
}
