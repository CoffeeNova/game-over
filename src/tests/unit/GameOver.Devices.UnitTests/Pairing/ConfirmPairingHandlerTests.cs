using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices.Models;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.ConfirmPairing;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Devices.UnitTests.Pairing;

public sealed class ConfirmPairingHandlerTests
{
    private const string Code = "BCDFGHJK";
    private const string Name = "Misha's PC";
    private static readonly DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly Guid _parentId = Guid.NewGuid();
    private FakeTimeProvider _clock = null!;
    private ICallerContext _caller = null!;
    private IRepository<PairingRequest> _pairings = null!;
    private IRepository<Device> _devices = null!;
    private IReadRepository<Device> _deviceReader = null!;
    private IPairingCommits _commits = null!;
    private IDeviceIdentities _identities = null!;
    private ConfirmPairingHandler _handler = null!;
    private PairingRequest _pairing = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static Task<PairingCommitResult> Committed => Task.FromResult<PairingCommitResult>(new PairingCommitted());

    private static Task<PairingCommitResult> Conflict =>
        Task.FromResult<PairingCommitResult>(new PairingConflictError());

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(_now);
        _caller = Substitute.For<ICallerContext>();
        _caller.Caller.Returns(new ParentCaller(_parentId));
        _caller.FamilyIds.Returns([_familyId]);
        _pairings = Substitute.For<IRepository<PairingRequest>>();
        _devices = Substitute.For<IRepository<Device>>();
        _deviceReader = Substitute.For<IReadRepository<Device>>();
        _commits = Substitute.For<IPairingCommits>();
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Committed);
        _identities = Substitute.For<IDeviceIdentities>();
        _identities.Create(Arg.Any<CreateDeviceIdentityRequest>(), Arg.Any<CancellationToken>()).Returns(Created());
        _identities.Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Deactivated());
        _handler = new ConfirmPairingHandler(
            _caller,
            _pairings,
            _devices,
            _deviceReader,
            _commits,
            _identities,
            _clock,
            new FakeLogger<ConfirmPairingHandler>()
        );
        _pairing = Found(Started());
    }

    [Test]
    public async Task Handle_ReturnsNotFound_WhenCallerIsNotFamilyMember()
    {
        // Act
        var result = await Handle(familyId: Guid.NewGuid());

        // Assert
        result.Value.ShouldBeOfType<NotFoundError>();
        _pairings.ReceivedCalls().ShouldBeEmpty();
        _identities.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsValidationError_WhenNameHasBidiCharacter()
    {
        // Act
        var result = await Handle(name: "PC‮");

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        _pairings.ReceivedCalls().ShouldBeEmpty();
    }

    [TestCase("")]
    [TestCase("not a code")]
    public async Task Handle_ReturnsCodeError_WhenCodeIsMalformed(string code)
    {
        // Act
        var result = await Handle(code: code);

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _identities.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenCodeIsUnknown()
    {
        // Arrange
        _pairings
            .FirstOrDefault(Arg.Any<ISpecification<PairingRequest>>(), Cancellation)
            .Returns((PairingRequest?)null);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _identities.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenAccessIsUnavailable()
    {
        // Arrange
        _pairing.Claim(Guid.NewGuid(), _familyId, "PC", Guid.NewGuid(), _now);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _identities.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenClaimCommitConflicts()
    {
        // Arrange
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Conflict);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _identities.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_CreatesDeviceWithClaimedId_WhenPending()
    {
        // Act
        var result = await Handle();

        // Assert
        var model = result.Value.ShouldBeOfType<DeviceModel>();
        model.Id.ShouldBe(_pairing.DeviceId.ShouldNotBeNull());
        model.Name.ShouldBe(Name);
        _pairing.CompletedAt.ShouldBe(_now);
        _pairing.DeviceName.ShouldBeNull();
        await _identities
            .Received(1)
            .Create(
                Arg.Is<CreateDeviceIdentityRequest>(request => request.DeviceId == model.Id),
                Arg.Any<CancellationToken>()
            );
        _devices.Received(1).Add(Arg.Is<Device>(device => device.Id == model.Id && device.FamilyId == _familyId));
        await _commits.Received(3).Commit(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_PassesDeadline_WhenCreatingIdentity()
    {
        // Act
        await Handle();

        // Assert
        var expected = _now + PairingRequest.CompletionWindow;
        await _identities
            .Received(1)
            .Create(
                Arg.Is<CreateDeviceIdentityRequest>(request => request.NotAfter == expected),
                Arg.Any<CancellationToken>()
            );
    }

    [Test]
    public async Task Handle_ReturnsCompletionFailed_WhenProviderUnavailable()
    {
        // Arrange
        FailCreate(new IdentityProviderUnavailableError());

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCompletionFailedError>().RemainingAttempts.ShouldBe(2);
        _pairing.CompletionAttempts.ShouldBe(1);
        _devices.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Test]
    public async Task Handle_ReturnsCompletionFailed_WhenIdentityConflicts()
    {
        // Arrange
        FailCreate(new ConflictError());

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCompletionFailedError>().RemainingAttempts.ShouldBe(2);
        _devices.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Test]
    public async Task Handle_CompletesWithSameDeviceId_WhenSameParentRetries()
    {
        // Arrange
        FailCreate(new IdentityProviderUnavailableError());
        await Handle();
        var deviceId = _pairing.DeviceId.ShouldNotBeNull();
        _identities.Create(Arg.Any<CreateDeviceIdentityRequest>(), Arg.Any<CancellationToken>()).Returns(Created());

        // Act
        var result = await Handle(name: "Another name");

        // Assert
        var model = result.Value.ShouldBeOfType<DeviceModel>();
        model.Id.ShouldBe(deviceId);
        model.Name.ShouldBe(Name);
        await _identities
            .Received(2)
            .Create(
                Arg.Is<CreateDeviceIdentityRequest>(request => request.DeviceId == deviceId),
                Arg.Any<CancellationToken>()
            );
    }

    [Test]
    public async Task Handle_CompletesDevice_WhenThirdAttemptSucceeds()
    {
        // Arrange
        FailCreate(new IdentityProviderUnavailableError());
        await Handle();
        await Handle();
        _identities.Create(Arg.Any<CreateDeviceIdentityRequest>(), Arg.Any<CancellationToken>()).Returns(Created());

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<DeviceModel>();
        _pairing.CompletedAt.ShouldNotBeNull();
        _pairing.CompletionAttempts.ShouldBe(3);
    }

    [Test]
    public async Task Handle_AbandonsAndDeactivates_WhenThirdAttemptFails()
    {
        // Arrange
        FailCreate(new IdentityProviderUnavailableError());
        await Handle();
        await Handle();

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCompletionFailedError>().RemainingAttempts.ShouldBe(0);
        _pairing.AbandonedAt.ShouldBe(_now);
        await _identities.Received(1).Deactivate(_pairing.DeviceId.ShouldNotBeNull(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ReturnsCompletionFailed_WhenDeactivateAfterThirdFailureIsUnavailable()
    {
        // Arrange
        FailCreate(new IdentityProviderUnavailableError());
        _identities
            .Deactivate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new DeactivateDeviceIdentityResult(new IdentityProviderUnavailableError()));
        await Handle();
        await Handle();

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCompletionFailedError>().RemainingAttempts.ShouldBe(0);
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenOwnClaimWindowPassed()
    {
        // Arrange
        ClaimOwn();
        _clock.Advance(PairingRequest.CompletionWindow);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _pairing.AbandonedAt.ShouldNotBeNull();
        await _identities.Received(1).Deactivate(_pairing.DeviceId.ShouldNotBeNull(), Arg.Any<CancellationToken>());
        await _identities.DidNotReceiveWithAnyArgs().Create(default!, default);
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenOwnClaimHasNoAttemptsLeft()
    {
        // Arrange
        ClaimOwn();
        for (var attempt = 0; attempt < PairingRequest.MaxCompletionAttempts; attempt++)
            _pairing.RecordAttempt(_now);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        _pairing.AbandonedAt.ShouldNotBeNull();
        await _identities.Received(1).Deactivate(_pairing.DeviceId.ShouldNotBeNull(), Arg.Any<CancellationToken>());
        await _identities.DidNotReceiveWithAnyArgs().Create(default!, default);
    }

    [Test]
    public async Task Handle_DoesNotDeactivate_WhenAbandonCommitConflicts()
    {
        // Arrange
        ClaimOwn();
        _clock.Advance(PairingRequest.CompletionWindow);
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Conflict);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        await _identities.DidNotReceiveWithAnyArgs().Deactivate(default, default);
    }

    [Test]
    public async Task Handle_DoesNotDeactivate_WhenAbandonAfterThirdFailureConflicts()
    {
        // Arrange
        ClaimOwn();
        _pairing.RecordAttempt(_now);
        _pairing.RecordAttempt(_now);
        FailCreate(new IdentityProviderUnavailableError());
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Committed, _ => Conflict);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCompletionFailedError>().RemainingAttempts.ShouldBe(0);
        await _identities.DidNotReceiveWithAnyArgs().Deactivate(default, default);
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenAttemptCommitConflicts()
    {
        // Arrange
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Committed, _ => Conflict);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        await _identities.DidNotReceiveWithAnyArgs().Create(default!, default);
    }

    [Test]
    public async Task Handle_ReturnsCompletionFailed_WhenCompletionCommitConflicts()
    {
        // Arrange
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Committed, _ => Committed, _ => Conflict);
        var reloaded = Reloaded();
        reloaded.Abandon(_now);
        _pairings.GetById(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(reloaded);

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCompletionFailedError>().RemainingAttempts.ShouldBe(0);
        await _identities.DidNotReceiveWithAnyArgs().Deactivate(default, default);
    }

    [Test]
    public async Task Handle_ReturnsDevice_WhenReloadedRowWasCompletedConcurrently()
    {
        // Arrange
        _commits.Commit(Arg.Any<CancellationToken>()).Returns(_ => Committed, _ => Committed, _ => Conflict);
        var reloaded = Reloaded();
        reloaded.Complete(_now);
        _pairings.GetById(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(reloaded);
        var device = StoredDevice(reloaded.DeviceId.ShouldNotBeNull());
        _deviceReader.GetById(device.Id, Arg.Any<CancellationToken>()).Returns(device);
        _identities.Find(device.Id, Arg.Any<CancellationToken>()).Returns(Identity(device.Id));

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<DeviceModel>().Id.ShouldBe(device.Id);
    }

    [Test]
    public async Task Handle_ReturnsDevice_WhenCompletedBySameParentAndIdentityActive()
    {
        // Arrange
        ClaimOwn();
        _pairing.Complete(_now);
        var device = StoredDevice(_pairing.DeviceId.ShouldNotBeNull());
        _deviceReader.GetById(device.Id, Arg.Any<CancellationToken>()).Returns(device);
        _identities.Find(device.Id, Arg.Any<CancellationToken>()).Returns(Identity(device.Id));

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<DeviceModel>().Id.ShouldBe(device.Id);
        await _identities.DidNotReceiveWithAnyArgs().Create(default!, default);
    }

    [Test]
    public async Task Handle_ReturnsCodeError_WhenCompletedBySameParentAndIdentityNotFound()
    {
        // Arrange
        ClaimOwn();
        _pairing.Complete(_now);
        var device = StoredDevice(_pairing.DeviceId.ShouldNotBeNull());
        _deviceReader.GetById(device.Id, Arg.Any<CancellationToken>()).Returns(device);
        _identities
            .Find(device.Id, Arg.Any<CancellationToken>())
            .Returns(new FindDeviceIdentityResult(new NotFoundError()));

        // Act
        var result = await Handle();

        // Assert
        result.Value.ShouldBeOfType<PairingCodeError>();
        await _identities.DidNotReceiveWithAnyArgs().Create(default!, default);
    }

    private async Task<ConfirmPairingResult> Handle(Guid? familyId = null, string? code = null, string name = Name) =>
        await _handler.Handle(new ConfirmPairingCommand(familyId ?? _familyId, code ?? Code, name), Cancellation);

    private void ClaimOwn() =>
        _pairing
            .Claim(Guid.CreateVersion7(), _familyId, "Original", _parentId, _now)
            .Value.ShouldBeOfType<PairingRequest>();

    private PairingRequest Reloaded()
    {
        var reloaded = Started();
        reloaded.Claim(Guid.CreateVersion7(), _familyId, "Original", _parentId, _now);
        reloaded.RecordAttempt(_now);
        return reloaded;
    }

    private void FailCreate(IError error) =>
        _identities
            .Create(Arg.Any<CreateDeviceIdentityRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                error switch
                {
                    IdentityProviderUnavailableError unavailable => new CreateDeviceIdentityResult(unavailable),
                    ConflictError conflict => new CreateDeviceIdentityResult(conflict),
                    _ => throw new ArgumentOutOfRangeException(nameof(error)),
                }
            );

    private PairingRequest Found(PairingRequest pairing)
    {
        _pairings.FirstOrDefault(Arg.Any<ISpecification<PairingRequest>>(), Cancellation).Returns(pairing);
        _pairings.GetById(pairing.Id, Arg.Any<CancellationToken>()).Returns(pairing);
        return pairing;
    }

    private static PairingRequest Started() =>
        PairingRequest
            .Start(UserCode.From(Code), "normalized key", "Windows 11", "1.2.3", _now)
            .Value.ShouldBeOfType<PairingRequest>();

    private Device StoredDevice(Guid id) =>
        Device
            .Create(id, _familyId, Name, DevicePlatform.Windows, "Windows 11", "1.2.3")
            .Value.ShouldBeOfType<Device>();

    private static CreateDeviceIdentityResult Created() => Identity(Guid.Empty);

    private static DeviceIdentityModel Identity(Guid deviceId) =>
        new(deviceId, "subject", "key", new Uri("https://issuer.test/token"), "https://issuer.test", ["openid"]);

    private static DeactivateDeviceIdentityResult Deactivated() => new DeviceIdentityDeactivated(Guid.Empty);
}
