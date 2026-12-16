using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.UnitTests.Devices;

[TestFixture]
public sealed class DeviceTests
{
    [Test]
    public void Create_ReturnsDevice_WhenInputIsValid()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 15, 12, 30, 0, TimeSpan.Zero);

        // Act
        var result = Device.Create(familyId, "  Misha's PC  ", DevicePlatform.Windows, "Windows 11", "1.0", now);

        // Assert
        var device = result.Value.ShouldBeOfType<Device>();
        device.Id.ShouldNotBe(Guid.Empty);
        device.FamilyId.ShouldBe(familyId);
        device.Name.ShouldBe("Misha's PC");
        device.Platform.ShouldBe(DevicePlatform.Windows);
        device.OsVersion.ShouldBe("Windows 11");
        device.ClientVersion.ShouldBe("1.0");
        device.CreatedAt.ShouldBe(now);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Create_ReturnsValidationError_WhenNameIsEmpty(string name)
    {
        // Act
        var result = Create(name);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_ReturnsValidationError_WhenNameIsTooLong()
    {
        // Act
        var result = Create(new string('a', 61));

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Create_ReturnsDevice_WhenTrimmedNameHasMaximumLength()
    {
        // Arrange
        var name = new string('a', 60);

        // Act
        var result = Create($" {name} ");

        // Assert
        result.Value.ShouldBeOfType<Device>().Name.ShouldBe(name);
    }

    [TestCase("PC\u0000name")]
    [TestCase("\tPC")]
    [TestCase("PC\n")]
    [TestCase("PC\u0085name")]
    public void Create_ReturnsValidationError_WhenNameHasControlCharacter(string name)
    {
        // Act
        var result = Create(name);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase("Misha\u202Egpj.exe")]
    [TestCase("\u2066x")]
    [TestCase("x\u200E")]
    [TestCase("x\u200F")]
    [TestCase("x\u202A")]
    [TestCase("x\u202B")]
    [TestCase("x\u202C")]
    [TestCase("x\u202D")]
    [TestCase("x\u2067")]
    [TestCase("x\u2068")]
    [TestCase("x\u2069")]
    public void Create_ReturnsValidationError_WhenNameHasBidiCharacter(string name)
    {
        // Act
        var result = Create(name);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase(" ", "1.0")]
    [TestCase("Windows", " ")]
    [TestCase("Windows\n", "1.0")]
    [TestCase("Windows", "1.0\u202E")]
    public void Create_ReturnsValidationError_WhenClientTextIsInvalid(string osVersion, string clientVersion)
    {
        // Act
        var result = Device.Create(
            Guid.NewGuid(),
            "PC",
            DevicePlatform.Windows,
            osVersion,
            clientVersion,
            DateTimeOffset.UtcNow
        );

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void ReportClient_ReplacesValues_WhenValid()
    {
        // Arrange
        var device = Create("PC").Value.ShouldBeOfType<Device>();

        // Act
        var result = device.ReportClient("Windows 11", "2.0");

        // Assert
        result.ShouldBeNull();
        device.OsVersion.ShouldBe("Windows 11");
        device.ClientVersion.ShouldBe("2.0");
    }

    [TestCase(" ", "2.0")]
    [TestCase("Windows 11", " ")]
    public void ReportClient_ReturnsValidationError_WhenInvalid(string osVersion, string clientVersion)
    {
        // Arrange
        var device = Create("PC").Value.ShouldBeOfType<Device>();

        // Act
        var result = device.ReportClient(osVersion, clientVersion);

        // Assert
        result.ShouldNotBeNull();
        device.OsVersion.ShouldBe("Windows");
        device.ClientVersion.ShouldBe("1.0");
    }

    private static DeviceCreateResult Create(string name) =>
        Device.Create(Guid.NewGuid(), name, DevicePlatform.Windows, "Windows", "1.0", DateTimeOffset.UtcNow);
}
