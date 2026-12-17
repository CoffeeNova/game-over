using System.ComponentModel.DataAnnotations;
using System.Reflection;
using GameOver.Devices.Domain.Devices;
using GameOver.Shared.Contracts.Devices;

namespace GameOver.Devices.UnitTests.Devices;

[TestFixture]
public sealed class ReportClientRequestParityTests
{
    [TestCase(typeof(ReportClientRequest))]
    [TestCase(typeof(StartPairingRequest))]
    public void GetCustomAttribute_MatchesClientVersionsConstants_WhenRequestPropertiesAreRead(Type requestType)
    {
        // Arrange
        var os = requestType.GetProperty(nameof(ReportClientRequest.OsVersion)).ShouldNotBeNull();
        var client = requestType.GetProperty(nameof(ReportClientRequest.ClientVersion)).ShouldNotBeNull();

        // Act / Assert
        os.GetCustomAttribute<StringLengthAttribute>()
            .ShouldNotBeNull()
            .MaximumLength.ShouldBe(ClientVersions.OsVersionMaxLength);
        client
            .GetCustomAttribute<StringLengthAttribute>()
            .ShouldNotBeNull()
            .MaximumLength.ShouldBe(ClientVersions.ClientVersionMaxLength);
        os.GetCustomAttribute<RegularExpressionAttribute>().ShouldNotBeNull().Pattern.ShouldBe(ClientVersions.Pattern);
        client
            .GetCustomAttribute<RegularExpressionAttribute>()
            .ShouldNotBeNull()
            .Pattern.ShouldBe(ClientVersions.Pattern);
    }

    [Test]
    public void TryValidateObject_MatchesClientVersions_WhenClientVersionsVary()
    {
        // Arrange
        string?[] values =
        [
            null,
            string.Empty,
            " ",
            "Windows 11",
            "A._+-() 9",
            "\u202E",
            "line\n",
            new string('a', 50),
            new string('a', 51),
            new string('a', 100),
            new string('a', 101),
        ];

        // Act / Assert
        foreach (var value in values)
        {
            Check(value, "1.0");
            Check("Windows 11", value);
        }
    }

    private static void Check(string? os, string? version)
    {
        var request = new ReportClientRequest(os!, version!);
        var errors = new List<ValidationResult>();
        var valid = Validator.TryValidateObject(request, new ValidationContext(request), errors, true);
        valid.ShouldBe(
            ClientVersions.Validate(os, version) is ClientVersionsValid,
            $"os length {os?.Length}, version length {version?.Length}"
        );
    }
}
