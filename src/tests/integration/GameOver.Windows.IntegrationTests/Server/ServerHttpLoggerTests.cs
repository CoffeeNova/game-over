using GameOver.Windows.Infrastructure.Server;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.IntegrationTests.Server;

public class ServerHttpLoggerTests
{
    [Test]
    public void LogRequestStop_LogsHostAndOperationOnly_WhenUriHasPathAndQuery()
    {
        // Arrange
        var logger = new FakeLogger<ServerHttpLogger>();
        var sut = new ServerHttpLogger(logger);
        using var request = CreateRequest();
        using var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK);

        // Act
        sut.LogRequestStop(sut.LogRequestStart(request), request, response, TimeSpan.FromMilliseconds(5));

        // Assert
        var record = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Debug);
        AssertHostAndOperationOnly(record.Message);
        record.Message.ShouldContain("200");
    }

    [Test]
    public void LogRequestFailed_LogsAtDebug_WhenRequestThrows()
    {
        // Arrange
        var logger = new FakeLogger<ServerHttpLogger>();
        var sut = new ServerHttpLogger(logger);
        using var request = CreateRequest();

        // Act
        sut.LogRequestFailed(null, request, null, new HttpRequestException("secret=1"), TimeSpan.FromMilliseconds(5));

        // Assert
        var record = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Debug);
        AssertHostAndOperationOnly(record.Message);
        record.Exception.ShouldBeNull();
    }

    private static HttpRequestMessage CreateRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.org/health/live?secret=1");
        request.Options.Set(ServerHttpClient.Operation, "server.health.live");
        return request;
    }

    private static void AssertHostAndOperationOnly(string message)
    {
        message.ShouldContain("api.example.org");
        message.ShouldContain("server.health.live");
        message.ShouldNotContain("/health/live");
        message.ShouldNotContain("secret");
        message.ShouldNotContain("?");
    }
}
