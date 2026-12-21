using GameOver.Windows.Application.Credentials;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.UnitTests.Credentials;

public class DeviceCredentialsTests
{
    private static readonly byte[] _secret = [1, 2, 3, 4];
    private static readonly byte[] _blob = [9, 8, 7, 6];

    private ICredentialProtection _protection = null!;
    private IDeviceCredentialRecords _records = null!;
    private FakeLogger<DeviceCredentials> _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _protection = Substitute.For<ICredentialProtection>();
        _records = Substitute.For<IDeviceCredentialRecords>();
        _logger = new FakeLogger<DeviceCredentials>();
    }

    [Test]
    public async Task Save_WritesProtectedBytes_WhenCredentialIsGiven()
    {
        // Arrange
        _protection.Protect(_secret).Returns(_blob);

        // Act
        await Create().Save(new DeviceCredential(_secret), CancellationToken.None);

        // Assert
        await _records.Received(1).Write(_blob, CancellationToken.None);
    }

    [Test]
    public async Task Load_ReturnsCredential_WhenBlobIsReadable()
    {
        // Arrange
        _records.Read(CancellationToken.None).Returns(_blob);
        _protection.Unprotect(_blob).Returns((UnprotectResult)_secret);

        // Act
        var result = await Create().Load(CancellationToken.None);

        // Assert
        result.Value.ShouldBeOfType<DeviceCredential>().PrivateKeyPkcs8.ShouldBe(_secret);
    }

    [Test]
    public async Task Load_ReturnsNotPairedWithoutLog_WhenNoRecordExists()
    {
        // Arrange
        _records.Read(CancellationToken.None).Returns((byte[]?)null);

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
        _records.Read(CancellationToken.None).Returns(_blob);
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

    private DeviceCredentials Create() => new DeviceCredentials(_protection, _records, _logger);
}
