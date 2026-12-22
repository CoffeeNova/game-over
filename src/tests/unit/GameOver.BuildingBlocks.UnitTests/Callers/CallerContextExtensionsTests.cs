using GameOver.BuildingBlocks.Application.Callers;

namespace GameOver.BuildingBlocks.UnitTests.Callers;

public sealed class CallerContextExtensionsTests
{
    private readonly Guid _familyId = Guid.NewGuid();

    [Test]
    public void IsMemberOf_ReturnsTrue_WhenParentBelongsToFamily()
    {
        // Arrange
        var context = Context(new ParentCaller(Guid.NewGuid()), _familyId);

        // Act
        var result = context.IsMemberOf(_familyId);

        // Assert
        result.ShouldBeTrue();
    }

    [Test]
    public void IsMemberOf_ReturnsFalse_WhenParentBelongsToOtherFamily()
    {
        // Arrange
        var context = Context(new ParentCaller(Guid.NewGuid()), Guid.NewGuid());

        // Act
        var result = context.IsMemberOf(_familyId);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsMemberOf_ReturnsFalse_WhenCallerIsDevice()
    {
        // Arrange
        var context = Context(new DeviceCaller(Guid.NewGuid()), _familyId);

        // Act
        var result = context.IsMemberOf(_familyId);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsMemberOf_ReturnsFalse_WhenCallerIsAnonymous()
    {
        // Arrange
        var context = Context(new AnonymousCaller(), _familyId);

        // Act
        var result = context.IsMemberOf(_familyId);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsMemberOf_ReturnsFalse_WhenCallerIsSystem()
    {
        // Arrange
        var context = Context(new SystemCaller(), _familyId);

        // Act
        var result = context.IsMemberOf(_familyId);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void RequiredParentId_Throws_WhenCallerIsSystem()
    {
        // Arrange
        var context = Context(new SystemCaller(), _familyId);

        // Act and Assert
        Should.Throw<InvalidOperationException>(() => context.RequiredParentId);
    }

    [Test]
    public void RequiredDeviceId_Throws_WhenCallerIsSystem()
    {
        // Arrange
        var context = Context(new SystemCaller(), _familyId);

        // Act and Assert
        Should.Throw<InvalidOperationException>(() => context.RequiredDeviceId);
    }

    private static ICallerContext Context(Caller caller, params Guid[] familyIds)
    {
        var context = Substitute.For<ICallerContext>();
        context.Caller.Returns(caller);
        context.FamilyIds.Returns(familyIds);
        return context;
    }
}
