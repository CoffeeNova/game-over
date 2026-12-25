using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.Devices;
using GameOver.Identity.Application.Devices.CreateDeviceIdentity;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Identity.UnitTests.Devices;

public sealed class CreateDeviceIdentityHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
    private readonly Guid _deviceId = Guid.NewGuid();
    private readonly Guid _familyId = Guid.NewGuid();
    private InMemoryDeviceIdentities _identities = null!;
    private FakeMachineIdentities _provider = null!;
    private IDeviceIdentityLock _lock = null!;
    private FakeLogger<CreateDeviceIdentityHandler> _logger = null!;
    private CreateDeviceIdentityHandler _handler = null!;

    private const string Issuer = "https://issuer.test";

    [SetUp]
    public void SetUp()
    {
        _identities = new InMemoryDeviceIdentities();
        _provider = new FakeMachineIdentities();
        _lock = Substitute.For<IDeviceIdentityLock>();
        _logger = new FakeLogger<CreateDeviceIdentityHandler>();
        var options = Options.Create(
            new IdentityProviderOptions
            {
                Authority = new Uri(Issuer),
                Audience = "audience",
                ParentClientId = "web-panel",
            }
        );
        _handler = new CreateDeviceIdentityHandler(
            _lock,
            _identities.Repository,
            _provider,
            options,
            new FakeTimeProvider(_now),
            _logger
        );
    }

    [Test]
    public async Task Handle_CreatesMachineUserAndStoresIdentity_WhenNoIdentityExists()
    {
        // Act
        var result = await Send(Command());

        // Assert
        var model = result.Value.ShouldBeOfType<DeviceIdentityModel>();
        var user = _provider.Users.Values.ShouldHaveSingleItem();
        user.DeviceId.ShouldBe(_deviceId);
        user.FamilyId.ShouldBe(_familyId);
        user.Keys.ShouldHaveSingleItem().Value.ShouldBe(TestKeys.Rsa2048);
        var stored = _identities.Stored[_deviceId];
        stored.FamilyId.ShouldBe(_familyId);
        stored.PublicKey.ShouldBe(TestKeys.Rsa2048);
        stored.Issuer.ShouldBe(Issuer);
        stored.Subject.ShouldBe(user.Subject);
        stored.KeyId.ShouldBe(user.Keys.Single().Key);
        stored.Status.ShouldBe(DeviceIdentityStatus.Active);
        stored.CreatedAt.ShouldBe(_now);
        model.ShouldBe(Expected(user.Subject, stored.KeyId), new ModelComparer());
    }

    [TestCase(FakeStep.Find)]
    [TestCase(FakeStep.Create)]
    [TestCase(FakeStep.ReplaceKey)]
    [TestCase(FakeStep.SignIn)]
    public async Task Handle_LeavesOneMachineUserWithOneKey_WhenRetriedAfterProviderFailure(FakeStep step)
    {
        // Arrange
        _provider.FailBefore = step;
        var failed = await Send(Command());
        failed.Value.ShouldBeOfType<IdentityProviderUnavailableError>();

        // Act
        var result = await Send(Command());

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityModel>();
        var user = _provider.Users.Values.ShouldHaveSingleItem();
        _provider.CreateCalls.ShouldBe(1);
        user.FamilyId.ShouldBe(_familyId);
        user.Keys.ShouldHaveSingleItem().Key.ShouldBe(_identities.Stored[_deviceId].KeyId);
    }

    [Test]
    public async Task Handle_CompletesExistingMachineUser_WhenRetryFailsAgainAtSetFamily()
    {
        // Arrange
        _provider.FailBefore = FakeStep.ReplaceKey;
        var failedAtReplaceKey = await Send(Command());
        failedAtReplaceKey.Value.ShouldBeOfType<IdentityProviderUnavailableError>();
        _provider.FailBefore = FakeStep.SetFamily;
        var failedAtSetFamily = await Send(Command());
        failedAtSetFamily.Value.ShouldBeOfType<IdentityProviderUnavailableError>();

        // Act
        var result = await Send(Command());

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityModel>();
        _provider.CreateCalls.ShouldBe(1);
        _provider.Users.Values.ShouldHaveSingleItem().Keys.Count.ShouldBe(1);
        _identities.Stored.Count.ShouldBe(1);
    }

    [Test]
    public async Task Handle_ReturnsStoredIdentityWithoutProviderWrites_WhenRequestIsRepeated()
    {
        // Arrange
        var created = await Send(Command());
        var first = (DeviceIdentityModel)created.Value!;
        var callsAfterFirst = _provider.Calls;

        // Act
        var result = await Send(Command());

        // Assert
        result.Value.ShouldBeOfType<DeviceIdentityModel>().ShouldBe(first, new ModelComparer());
        _provider.Calls.ShouldBe(callsAfterFirst + 1);
        _provider.CreateCalls.ShouldBe(1);
    }

    [Test]
    public async Task Handle_ReturnsConflict_WhenStoredIdentityHasAnotherFamily()
    {
        // Arrange
        await Send(Command());

        // Act
        var result = await Send(Command(familyId: Guid.NewGuid()));

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        _provider.Users.Values.ShouldHaveSingleItem().FamilyId.ShouldBe(_familyId);
    }

    [Test]
    public async Task Handle_ReturnsConflict_WhenStoredIdentityHasAnotherKey()
    {
        // Arrange
        await Send(Command());

        // Act
        var result = await Send(Command(publicKey: TestKeys.RsaPem(2048)));

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        _provider.Users.Values.Single().Keys.Single().Value.ShouldBe(TestKeys.Rsa2048);
    }

    [Test]
    public async Task Handle_ReturnsConflict_WhenStoredIdentityIsDeactivated()
    {
        // Arrange
        await Send(Command());
        _identities.Stored[_deviceId].Deactivate(_now);

        // Act
        var result = await Send(Command());

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
    }

    [Test]
    public async Task Handle_ReturnsConflict_WhenUnstoredMachineUserIsInactive()
    {
        // Arrange
        _provider.Users.Add("subject-old", new FakeUser("subject-old", _deviceId) { IsActive = false });

        // Act
        var result = await Send(Command());

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        _provider.Users["subject-old"].Keys.ShouldBeEmpty();
        _identities.Stored.ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsIdentityProviderUnavailable_WhenProviderFails()
    {
        // Arrange
        _provider.FailBefore = FakeStep.ReplaceKey;

        // Act
        var result = await Send(Command());

        // Assert
        result.Value.ShouldBeOfType<IdentityProviderUnavailableError>();
        _identities.Stored.ShouldBeEmpty();
    }

    [Test]
    public async Task Handle_ReturnsConflict_WhenDeadlinePassed()
    {
        // Act
        var result = await Send(Command(notAfter: _now));

        // Assert
        result.Value.ShouldBeOfType<ConflictError>();
        _provider.Calls.ShouldBe(0);
    }

    [Test]
    public async Task Handle_ReturnsValidationErrorWithoutLockOrProviderCalls_WhenKeyIsInvalid()
    {
        // Act
        var result = await Send(Command(publicKey: TestKeys.RsaPem(1024)));

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
        _provider.Calls.ShouldBe(0);
        await _lock.DidNotReceiveWithAnyArgs().Acquire(default, default);
    }

    [Test]
    public async Task Handle_LocksDeviceBeforeReading_WhenCommandIsHandled()
    {
        // Act
        await Send(Command());

        // Assert
        Received.InOrder(() =>
        {
            _lock.Acquire(_deviceId, Arg.Any<CancellationToken>());
            _identities.Repository.GetById(_deviceId, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Handle_LogsDeviceIdOnly_WhenCreated()
    {
        // Act
        await Send(Command());

        // Assert
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldBe($"Creating device identity {_deviceId}.");
    }

    [Test]
    public void ToString_OmitsPublicKey_WhenCommandAndRequestArePrinted()
    {
        // Arrange
        var command = Command();
        var request = new CreateDeviceIdentityRequest(_deviceId, _familyId, TestKeys.Rsa2048, _now.AddMinutes(10));

        // Act
        var texts = new[] { command.ToString(), request.ToString() };

        // Assert
        texts.ShouldAllBe(text => !text.Contains("PUBLIC KEY", StringComparison.Ordinal));
    }

    private async Task<CreateDeviceIdentityResult> Send(CreateDeviceIdentityCommand command)
    {
        try
        {
            var result = await _handler.Handle(command, CancellationToken.None);
            if (result.Value is DeviceIdentityModel)
                _identities.Commit();
            else
                _identities.Rollback();
            return result;
        }
        catch
        {
            _identities.Rollback();
            throw;
        }
    }

    private CreateDeviceIdentityCommand Command(
        Guid? familyId = null,
        string? publicKey = null,
        DateTimeOffset? notAfter = null
    ) => new(_deviceId, familyId ?? _familyId, publicKey ?? TestKeys.Rsa2048, notAfter ?? _now.AddMinutes(10));

    private DeviceIdentityModel Expected(string subject, string keyId) =>
        new(
            _deviceId,
            subject,
            keyId,
            FakeMachineIdentities.SignIn.TokenEndpoint,
            FakeMachineIdentities.SignIn.AssertionAudience,
            FakeMachineIdentities.SignIn.Scopes
        );

    private sealed class ModelComparer : IEqualityComparer<DeviceIdentityModel>
    {
        public bool Equals(DeviceIdentityModel? x, DeviceIdentityModel? y) =>
            x is not null
            && y is not null
            && x with { Scopes = [] } == y with { Scopes = [] }
            && x.Scopes.SequenceEqual(y.Scopes);

        public int GetHashCode(DeviceIdentityModel obj) => obj.DeviceId.GetHashCode();
    }
}
