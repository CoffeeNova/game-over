using System.ComponentModel.DataAnnotations;
using System.Reflection;
using GameOver.Devices.Domain;
using GameOver.Shared.Contracts.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

[TestFixture]
public sealed class CurrentDeviceValidationParityTests
{
    [Test]
    public void ReportClientRequest_MatchesDomainConstants_WhenValidationAttributesAreRead()
    {
        // Arrange
        var os = typeof(ReportClientRequest).GetProperty(nameof(ReportClientRequest.OsVersion)).ShouldNotBeNull();
        var client = typeof(ReportClientRequest)
            .GetProperty(nameof(ReportClientRequest.ClientVersion))
            .ShouldNotBeNull();

        // Act / Assert
        os.GetCustomAttribute<StringLengthAttribute>()
            .ShouldNotBeNull()
            .MaximumLength.ShouldBe(ClientText.OsVersionMaxLength);
        client
            .GetCustomAttribute<StringLengthAttribute>()
            .ShouldNotBeNull()
            .MaximumLength.ShouldBe(ClientText.ClientVersionMaxLength);
        os.GetCustomAttribute<RegularExpressionAttribute>().ShouldNotBeNull().Pattern.ShouldBe(ClientText.Pattern);
        client.GetCustomAttribute<RegularExpressionAttribute>().ShouldNotBeNull().Pattern.ShouldBe(ClientText.Pattern);
    }

    [Test]
    public void ReportClientRequest_MatchesDomainValidation_WhenClientTextVaries()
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
            ClientText.Validate(os, version) is null,
            $"os length {os?.Length}, version length {version?.Length}"
        );
    }
}
