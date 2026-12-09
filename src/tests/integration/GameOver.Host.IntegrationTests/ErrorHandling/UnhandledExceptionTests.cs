using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GameOver.Identity.Application.Accounts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute.Core;

namespace GameOver.Host.IntegrationTests.ErrorHandling;

public sealed class UnhandledExceptionTests
{
    private const string Sentinel = "sentinel-7f3c";

    [TestCase("Testing")]
    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Register_Returns500ProblemWithoutExceptionDetails_WhenEndpointThrows(string environmentName)
    {
        // Arrange
        await using var factory = ThrowingAccounts.CreateFactory(environmentName, Throw);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync(ThrowingAccounts.Registrations, ThrowingAccounts.ValidBody);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadAsStringAsync();
        ShouldNotRevealException(body);
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("status").GetInt32().ShouldBe(500);
        json.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Test]
    public async Task Register_LogsOneErrorWithTraceId_WhenEndpointThrows()
    {
        // Arrange
        await using var factory = ThrowingAccounts.CreateFactory("Testing", Throw);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync(ThrowingAccounts.Registrations, ThrowingAccounts.ValidBody);

        // Assert
        var traceId = await TraceIdOf(response);
        var errors = ThrowingAccounts.Logs(factory).Where(record => record.Level >= LogLevel.Error).ToList();
        var error = errors.ShouldHaveSingleItem();
        error.Category.ShouldBe("GameOver.Host.ErrorHandling.UnhandledExceptionHandler");
        error.Level.ShouldBe(LogLevel.Error);
        error.Exception.ShouldNotBeNull().Message.ShouldBe(Sentinel);
        error.GetStructuredStateValue("TraceId").ShouldBe(traceId);
        error.GetStructuredStateValue("Method").ShouldBe("POST");
        error.GetStructuredStateValue("Route").ShouldBe("/api/v1/registrations");
    }

    [Test]
    public async Task Register_Returns500WithoutExceptionDetails_WhenClientAcceptsOnlyHtml()
    {
        // Arrange
        await using var factory = ThrowingAccounts.CreateFactory("Testing", Throw);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, ThrowingAccounts.Registrations);
        request.Content = JsonContent.Create(ThrowingAccounts.ValidBody);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        ShouldNotRevealException(await response.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Register_LogsNoError_WhenClientDisconnects()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var factory = ThrowingAccounts.CreateFactory(
            "Testing",
            call => WaitForAbort(call, started),
            logRequestLines: true
        );
        using var client = factory.CreateClient();
        using var disconnect = new CancellationTokenSource();

        // Act
        var post = client.PostAsJsonAsync(ThrowingAccounts.Registrations, ThrowingAccounts.ValidBody, disconnect.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await disconnect.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(post);
        await WaitUntilRequestFinished(factory);

        // Assert
        ThrowingAccounts.Logs(factory).ShouldNotContain(record => record.Level >= LogLevel.Error);
    }

    private static Task<ParentAccount?> Throw(CallInfo call) => throw new InvalidOperationException(Sentinel);

    private static async Task<ParentAccount?> WaitForAbort(CallInfo call, TaskCompletionSource started)
    {
        started.SetResult();
        await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
        return null;
    }

    // The client sees the cancellation before the server pipeline has finished; hosting logs this record last.
    private static async Task WaitUntilRequestFinished(GameOverFactory factory)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!ThrowingAccounts.Logs(factory).Any(IsRequestFinished))
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }

    private static bool IsRequestFinished(FakeLogRecord record) =>
        record.Category == "Microsoft.AspNetCore.Hosting.Diagnostics"
        && record.Message.StartsWith("Request finished", StringComparison.Ordinal);

    private static void ShouldNotRevealException(string body)
    {
        body.ShouldNotContain(Sentinel);
        body.ShouldNotContain("InvalidOperationException");
        body.ShouldNotContain(" at ");
    }

    private static async Task<string?> TraceIdOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("traceId").GetString();
    }
}
