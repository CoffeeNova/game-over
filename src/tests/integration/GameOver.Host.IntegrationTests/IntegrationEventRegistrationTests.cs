using GameOver.BuildingBlocks.Application.Events;
using GameOver.Host.IntegrationTests.Identity.Parents;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

public sealed class IntegrationEventRegistrationTests
{
    [Test]
    public async Task AddIntegrationEventHandler_IsUsedForEveryHandler_WhenHostIsBuilt()
    {
        // Arrange
        List<ServiceDescriptor> registrations = [];

        // Act
        await using var host = await ParentTokenTestHost.Create(configure: services =>
            registrations.AddRange(services)
        );

        // Assert
        var handlers = registrations.Where(IsHandler).ToList();
        handlers.ShouldNotBeEmpty();
        // The dispatcher does not see a handler without a key, and the event is deleted as delivered (ADR-0031).
        handlers.ShouldAllBe(descriptor => descriptor.IsKeyedService);
    }

    private static bool IsHandler(ServiceDescriptor descriptor) =>
        descriptor.ServiceType.IsGenericType
        && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>);
}
