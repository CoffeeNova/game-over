using System.Net;
using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Identity.Application.Devices.Models;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

// Each case needs its own host: the provider metadata is cached after the first request.
public sealed class DeviceTokenFailureTests
{
    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _familyId = Guid.NewGuid();

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string Subject => FakeMachineIdentityProvider.Subject(_deviceId);

    [Test]
    public async Task DeviceOnly_Returns500_WhenProviderMetadataIsUnavailable()
    {
        // Arrange
        await using var host = await DeviceTokenTestHost.Create();
        await host.Pair(_deviceId, _familyId);
        host.Issuer.DiscoveryStatus = HttpStatusCode.ServiceUnavailable;
        host.UseToken(host.Issuer.IssueDevice(Subject, _familyId));

        // Act
        using var response = await host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Test]
    public async Task DeviceOnly_Returns500_WhenRegistryQueryThrows()
    {
        // Arrange
        await using var host = await DeviceTokenTestHost.Create(services =>
            services.Replace(ServiceDescriptor.Scoped(_ => FailingRegistry()))
        );
        await host.Pair(_deviceId, _familyId);
        host.UseToken(host.Issuer.IssueDevice(Subject, _familyId));

        // Act
        using var response = await host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    private static IReadRepository<DeviceIdentity> FailingRegistry()
    {
        var registry = Substitute.For<IReadRepository<DeviceIdentity>>();
        registry
            .FirstOrDefault(Arg.Any<ISpecification<DeviceIdentity, RegisteredDevice>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<RegisteredDevice?>(new InvalidOperationException("Registry is down.")));
        return registry;
    }
}
