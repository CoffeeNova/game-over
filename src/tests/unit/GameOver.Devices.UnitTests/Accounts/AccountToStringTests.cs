using GameOver.Devices.Application.Accounts.Models;
using GameOver.Devices.Application.Accounts.ReportAccounts;
using GameOver.Devices.Domain.Accounts;
using GameOver.Shared.Contracts.Devices;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class AccountToStringTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private const string Name = "PrivateName 815";

    [Test]
    public void ToString_ContainsNoPersonalData_WhenReportIsPrinted()
    {
        // Arrange
        var report = new AccountReport(Sid, Name, true);

        // Act
        var text = report.ToString();

        // Assert
        text.ShouldBe(nameof(AccountReport));
    }

    [Test]
    public void ToString_ContainsNoPersonalData_WhenCommandIsPrinted()
    {
        // Arrange
        var command = new ReportAccountsCommand([new AccountReport(Sid, Name, true)]);

        // Act
        var text = command.ToString();

        // Assert
        text.ShouldBe(nameof(ReportAccountsCommand));
    }

    [Test]
    public void ToString_ContainsOnlyId_WhenModelIsPrinted()
    {
        // Arrange
        var model = new DeviceAccountModel(Guid.NewGuid(), Name, true, Guid.NewGuid());

        // Act
        var text = model.ToString();

        // Assert
        text.ShouldBe($"{nameof(DeviceAccountModel)} {model.Id}");
    }

    [Test]
    public void ToString_ContainsNoName_WhenResponseIsPrinted()
    {
        // Arrange
        var response = new DeviceAccountResponse(Guid.NewGuid(), Name, true, Guid.NewGuid());

        // Act
        var text = response.ToString();

        // Assert
        text.ShouldNotContain(Name);
    }
}
