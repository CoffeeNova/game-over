using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.Models;
using GameOver.Devices.Application.Pairing.StartPairing;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.UnitTests.Pairing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StartPairingHandlerTests
{
    private readonly IRepository<PairingAggregate> _pairings = Substitute.For<IRepository<PairingAggregate>>();
    private readonly IDevicePublicKeys _keys = Substitute.For<IDevicePublicKeys>();
    private readonly IUserCodeGenerator _codes = Substitute.For<IUserCodeGenerator>();
    private readonly ILogger<StartPairingHandler> _logger = Substitute.For<ILogger<StartPairingHandler>>();
    private static readonly StartPairingCommand _command = new("input", "Windows 11", "1.2.3");
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Handle_StoresNormalizedPem_WhenKeyIsValid()
    {
        // Arrange
        _keys.Normalize(_command.PublicKey).Returns(new NormalizedDevicePublicKey("normalized"));
        _codes.Generate().Returns(UserCode.From("BCDFGHJK"));

        // Act
        var result = await Handler().Handle(_command, Cancellation);

        // Assert
        var started = result.Value.ShouldBeOfType<PairingStartedModel>();
        _pairings
            .Received(1)
            .Add(
                Arg.Is<PairingAggregate>(pairing =>
                    pairing.PublicKey == "normalized" && pairing.Id == started.PairingId
                )
            );
    }

    [Test]
    public async Task Handle_ReturnsValidationError_WhenKeyIsInvalid()
    {
        // Arrange
        var invalid = new ValidationError(["Invalid key."]);
        _keys.Normalize(_command.PublicKey).Returns(invalid);

        // Act
        var result = await Handler().Handle(_command, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>().ShouldBeSameAs(invalid);
        _pairings.DidNotReceive().Add(Arg.Any<PairingAggregate>());
    }

    [Test]
    public async Task Handle_ReturnsCapacityError_WhenPendingReachesMaximum()
    {
        // Arrange
        _pairings.Count(Arg.Any<ISpecification<PairingAggregate>>(), Cancellation).Returns(2);

        // Act
        var result = await Handler().Handle(_command, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingCapacityError>();
        _pairings.DidNotReceive().Add(Arg.Any<PairingAggregate>());
        _logger
            .ReceivedCalls()
            .ShouldContain(call =>
                call.GetMethodInfo().Name == nameof(ILogger.Log) && Equals(call.GetArguments()[0], LogLevel.Warning)
            );
    }

    [Test]
    public async Task Handle_RetriesWithNewCode_WhenCodeIsTaken()
    {
        // Arrange
        _keys.Normalize(_command.PublicKey).Returns(new NormalizedDevicePublicKey("normalized"));
        _codes.Generate().Returns(UserCode.From("BCDFGHJK"), UserCode.From("LMNPQRST"));
        _pairings.Any(Arg.Any<ISpecification<PairingAggregate>>(), Cancellation).Returns(true, false);

        // Act
        var result = await Handler().Handle(_command, Cancellation);

        // Assert
        result.Value.ShouldBeOfType<PairingStartedModel>().UserCode.ShouldBe("LMNP-QRST");
        _pairings.Received(1).Add(Arg.Is<PairingAggregate>(pairing => pairing.UserCode == "LMNPQRST"));
    }

    [Test]
    public async Task Handle_Throws_WhenCodeIsTakenFourTimes()
    {
        // Arrange
        _keys.Normalize(_command.PublicKey).Returns(new NormalizedDevicePublicKey("normalized"));
        _codes.Generate().Returns(UserCode.From("BCDFGHJK"));
        _pairings.Any(Arg.Any<ISpecification<PairingAggregate>>(), Cancellation).Returns(true);

        // Act
        var handle = async () => await Handler().Handle(_command, Cancellation);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(handle);
        _codes.Received(4).Generate();
        _pairings.DidNotReceive().Add(Arg.Any<PairingAggregate>());
    }

    private StartPairingHandler Handler() =>
        new(
            _pairings,
            _keys,
            _codes,
            TimeProvider.System,
            Options.Create(new PairingOptions { MaxPending = 2 }),
            _logger
        );
}
