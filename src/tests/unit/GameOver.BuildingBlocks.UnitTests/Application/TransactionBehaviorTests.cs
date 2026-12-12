using GameOver.BuildingBlocks.Application.Behaviors;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Contracts.Errors;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.UnitTests.Application;

public sealed class TransactionBehaviorTests
{
    private const string ModuleKey = "GameOver.BuildingBlocks.UnitTests";

    [Test]
    public async Task Handle_SavesChanges_WhenResponseIsSuccessCase()
    {
        // Arrange
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var behavior = CreateBehavior<TestCommand, TestResult>(unitOfWork);

        // Act
        await behavior.Handle(new TestCommand(), (_, _) => new ValueTask<TestResult>(new TestSuccess()), default);

        // Assert
        await unitOfWork.Received(1).SaveChanges(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_DoesNotSaveChanges_WhenResponseIsErrorCase()
    {
        // Arrange
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var behavior = CreateBehavior<TestCommand, TestResult>(unitOfWork);

        // Act
        await behavior.Handle(new TestCommand(), (_, _) => new ValueTask<TestResult>(new NotFoundError()), default);

        // Assert
        await unitOfWork.DidNotReceive().SaveChanges(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_SavesChanges_WhenResponseIsNotUnion()
    {
        // Arrange
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var behavior = CreateBehavior<TestUnitCommand, Unit>(unitOfWork);

        // Act
        await behavior.Handle(new TestUnitCommand(), (_, _) => new ValueTask<Unit>(Unit.Value), default);

        // Assert
        await unitOfWork.Received(1).SaveChanges(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_Throws_WhenNoUnitOfWorkIsRegisteredForAssembly()
    {
        // Arrange
        var behavior = new TransactionBehavior<TestCommand, TestResult>(new ServiceCollection().BuildServiceProvider());

        // Act
        var exception = await Should.ThrowAsync<InvalidOperationException>(async () =>
            await behavior.Handle(new TestCommand(), (_, _) => new ValueTask<TestResult>(new TestSuccess()), default)
        );

        // Assert
        exception.Message.ShouldContain(ModuleKey);
    }

    [Test]
    public async Task Handle_ReturnsHandlerResponse_WhenErrorCase()
    {
        // Arrange
        var behavior = CreateBehavior<TestCommand, TestResult>(Substitute.For<IUnitOfWork>());
        var error = new NotFoundError();

        // Act
        var result = await behavior.Handle(new TestCommand(), (_, _) => new ValueTask<TestResult>(error), default);

        // Assert
        result.Value.ShouldBeSameAs(error);
    }

    private static TransactionBehavior<TMessage, TResponse> CreateBehavior<TMessage, TResponse>(IUnitOfWork unitOfWork)
        where TMessage : IBaseCommand
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton(ModuleKey, unitOfWork);
        return new TransactionBehavior<TMessage, TResponse>(services.BuildServiceProvider());
    }
}

public sealed record TestCommand : ICommand<TestResult>;

public sealed record TestUnitCommand : ICommand;

public sealed record TestSuccess;

public union TestResult(TestSuccess, NotFoundError);
