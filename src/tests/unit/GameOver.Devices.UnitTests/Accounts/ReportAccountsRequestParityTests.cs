using System.ComponentModel.DataAnnotations;
using System.Reflection;
using GameOver.Devices.Domain.Accounts;
using GameOver.Shared.Contracts.Devices;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class ReportAccountsRequestParityTests
{
    [Test]
    public void GetCustomAttribute_MatchesDomainLimit_WhenRequestIsRead()
    {
        // Arrange
        var accounts = typeof(ReportAccountsRequest)
            .GetProperty(nameof(ReportAccountsRequest.Accounts))
            .ShouldNotBeNull();

        // Act
        var maximum = accounts.GetCustomAttribute<MaxLengthAttribute>().ShouldNotBeNull().Length;

        // Assert
        maximum.ShouldBe(AccountInventory.MaxReported);
    }

    [Test]
    public void ToString_ContainsNoPersonalData_WhenRequestIsPrinted()
    {
        // Arrange
        var account = new ReportedAccount("S-1-5-21-1-2-3-1001", "Masha", true);
        var request = new ReportAccountsRequest([account]);

        // Act
        var texts = $"{request} {account}";

        // Assert
        texts.ShouldBe($"{nameof(ReportAccountsRequest)} {nameof(ReportedAccount)}");
    }
}
