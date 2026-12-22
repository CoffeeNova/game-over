using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class DeviceAccountTests
{
    [Test]
    public void ToString_ContainsNoPersonalData_WhenReportIsPrinted()
    {
        // Arrange
        var report = new AccountReport("S-1-5-21-1-2-3-1001", "Masha", true);

        // Act
        var text = report.ToString();

        // Assert
        text.ShouldBe(nameof(AccountReport));
    }
}
