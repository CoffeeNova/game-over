using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.UnitTests.Callers;

public sealed class CallerContextTests
{
    [Test]
    public void Caller_IsAnonymous_WhenNotInitialized()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ICallerContext>();

        // Act
        var caller = context.Caller;

        // Assert
        caller.ShouldBeOfType<AnonymousCaller>();
        context.FamilyIds.ShouldBeEmpty();
    }

    [Test]
    public void Initialize_ExposesCallerAndFamilies_WhenInitializedOnce()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var writer = scope.ServiceProvider.GetRequiredService<ICallerContextWriter>();
        var context = scope.ServiceProvider.GetRequiredService<ICallerContext>();
        var parentId = Guid.NewGuid();
        Guid[] familyIds = [Guid.NewGuid(), Guid.NewGuid()];

        // Act
        writer.Initialize(new ParentCaller(parentId), familyIds);

        // Assert
        context.Caller.ShouldBe(new ParentCaller(parentId));
        context.FamilyIds.ShouldBe(familyIds);
    }

    [Test]
    public void Initialize_StoresCopyOfFamilyIds_WhenSourceListIsMutatedAfterwards()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var writer = scope.ServiceProvider.GetRequiredService<ICallerContextWriter>();
        var context = scope.ServiceProvider.GetRequiredService<ICallerContext>();
        var familyId = Guid.NewGuid();
        List<Guid> source = [familyId];
        writer.Initialize(new ParentCaller(Guid.NewGuid()), source);

        // Act
        source.Add(Guid.NewGuid());
        source.Clear();

        // Assert
        context.FamilyIds.ShouldBe([familyId]);
    }

    [Test]
    public void Initialize_Throws_WhenInitializedTwice()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var writer = scope.ServiceProvider.GetRequiredService<ICallerContextWriter>();
        writer.Initialize(new AnonymousCaller(), []);

        // Act
        var act = () => writer.Initialize(new ParentCaller(Guid.NewGuid()), []);

        // Assert
        Should.Throw<InvalidOperationException>(act);
    }

    [Test]
    public void AddCallerContext_ResolvesOneInstancePerScope_WhenBothInterfacesAreRequested()
    {
        // Arrange
        using var provider = BuildProvider();
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var writer = firstScope.ServiceProvider.GetRequiredService<ICallerContextWriter>();
        var firstContext = firstScope.ServiceProvider.GetRequiredService<ICallerContext>();
        var secondContext = secondScope.ServiceProvider.GetRequiredService<ICallerContext>();
        var deviceId = Guid.NewGuid();

        // Act
        writer.Initialize(new DeviceCaller(deviceId), [Guid.NewGuid()]);

        // Assert
        firstContext.Caller.ShouldBe(new DeviceCaller(deviceId));
        secondContext.Caller.ShouldBeOfType<AnonymousCaller>();
    }

    private static ServiceProvider BuildProvider()
    {
        return new ServiceCollection().AddCallerContext().BuildServiceProvider();
    }
}
