using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain.Credentials;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.UnitTests.Credentials;

public class DeviceCredentialsTests
{
    private static readonly byte[] _secret = [1, 2, 3, 4];
    private static readonly byte[] _blob = [9, 8, 7, 6];
    private static readonly DateTimeOffset _now = new(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private ICredentialProtection _protection = null!;
    private IRepository<StoredDeviceCredential> _credentials = null!;
    private TimeProvider _time = null!;
    private FakeLogger<DeviceCredentials> _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _protection = Substitute.For<ICredentialProtection>();
        _credentials = Substitute.For<IRepository<StoredDeviceCredential>>();
        _time = Substitute.For<TimeProvider>();
        _time.GetUtcNow().Returns(_now);
        _logger = new FakeLogger<DeviceCredentials>();
    }

    [Test]
    public async Task Save_AddsProtectedKey_WhenNoneIsStored()
    {
        // Arrange
        StoreNothing();
        _protection.Protect(_secret).Returns(_blob);

        // Act
        await Create().Save(new DeviceCredential(_secret), CancellationToken.None);

        // Assert
        _credentials
            .Received(1)
            .Add(
                Arg.Is<StoredDeviceCredential>(stored =>
                    stored.Id == StoredDeviceCredential.SingleId
                    && stored.ProtectedKey == _blob
                    && stored.WrittenAt == _now
                )
            );
    }

    [Test]
    public async Task Save_ReplacesProtectedKey_WhenOneIsStored()
    {
        // Arrange
        var stored = Store([5, 5]);
        _protection.Protect(_secret).Returns(_blob);

        // Act
        await Create().Save(new DeviceCredential(_secret), CancellationToken.None);

        // Assert
        stored.ProtectedKey.ShouldBe(_blob);
        stored.WrittenAt.ShouldBe(_now);
        _credentials.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Test]
    public async Task Load_ReturnsCredential_WhenBlobIsReadable()
    {
        // Arrange
        Store(_blob);
        _protection.Unprotect(_blob).Returns((UnprotectResult)_secret);

        // Act
        var result = await Create().Load(CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<DeviceCredential>().PrivateKeyPkcs8.ShouldBe(_secret);
    }

    [Test]
    public async Task Load_ReturnsNotPairedWithoutLog_WhenNoneIsStored()
    {
        // Arrange
        StoreNothing();

        // Act
        var result = await Create().Load(CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<DeviceNotPaired>();
        _protection.DidNotReceiveWithAnyArgs().Unprotect(default!);
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Load_ReturnsNotPairedAndWarns_WhenBlobIsUnreadable()
    {
        // Arrange
        Store(_blob);
        _protection.Unprotect(_blob).Returns((UnprotectResult)new CredentialUnreadableError());

        // Act
        var result = await Create().Load(CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<DeviceNotPaired>();
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldBe("Device credential cannot be decrypted; the device is treated as not paired.");
        record.Exception.ShouldBeNull();
    }

    private StoredDeviceCredential Store(byte[] protectedKey)
    {
        var stored = new StoredDeviceCredential(protectedKey, _now.AddDays(-1));
        _credentials.GetById(StoredDeviceCredential.SingleId, CancellationToken.None).Returns(stored);
        return stored;
    }

    private void StoreNothing() =>
        _credentials
            .GetById(StoredDeviceCredential.SingleId, CancellationToken.None)
            .Returns((StoredDeviceCredential?)null);

    private DeviceCredentials Create() => new DeviceCredentials(_protection, _credentials, _time, _logger);
}
