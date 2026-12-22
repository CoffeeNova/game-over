using System.Globalization;
using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionOptionsValidatorTests
{
    [TestCase("00:00:01")]
    [TestCase("00:00:30")]
    [TestCase("00:05:00")]
    public void Validate_Succeeds_WhenIntervalIsInRange(string value)
    {
        // Act
        var result = Validate(value);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase("00:00:00")]
    [TestCase("-00:00:05")]
    [TestCase("00:00:00.999")]
    [TestCase("00:05:00.001")]
    [TestCase("30")] // TimeSpan reads a bare number as days.
    public void Validate_Fails_WhenIntervalIsOutOfRange(string value)
    {
        // Act
        var result = Validate(value);

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Sessions:RefreshInterval");
    }

    private static ValidateOptionsResult Validate(string value)
    {
        var options = new SessionOptions { RefreshInterval = TimeSpan.Parse(value, CultureInfo.InvariantCulture) };
        return new SessionOptionsValidator().Validate(null, options);
    }
}
