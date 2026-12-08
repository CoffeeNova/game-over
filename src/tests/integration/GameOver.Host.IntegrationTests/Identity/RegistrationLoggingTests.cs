using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class RegistrationLoggingTests
{
    private const string Registrations = "/api/v1/registrations";
    private const string Email = "log-probe+x@example.com";
    private const string TypedEmail = "  Log-Probe+X@Example.COM ";
    private const string Password = "Pr0be-secret-value";

    // Part of every form of the probe addresses, including JSON-escaped and URL-encoded ones.
    private const string EmailFragment = "log-probe";

    [TestCase("Testing")]
    [TestCase("Production")]
    public async Task Register_LogsNeitherEmailNorPassword_WhenRequestsSucceedAndFail(string environmentName)
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        await using var factory = CreateFactory(database, environmentName);
        using var client = factory.CreateClient();

        // Act
        await RegisterNewDuplicateAndInvalid(client);

        // Assert
        var texts = CapturedTexts(factory);
        texts.ShouldNotContain(text => text.Contains(EmailFragment, StringComparison.OrdinalIgnoreCase));
        texts.ShouldNotContain(text => text.Contains(Password, StringComparison.OrdinalIgnoreCase));
    }

    private static GameOverFactory CreateFactory(RegistrationDatabase database, string environmentName) =>
        new(
            database.ConnectionString,
            services =>
            {
                services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
                // A failing hand-over is logged by the domain event dispatch, with the event and its exception.
                EmailVerificationTestHost.FailEmails(services);
            },
            environmentName: environmentName
        );

    private static async Task RegisterNewDuplicateAndInvalid(HttpClient client)
    {
        await Post(client, Email, Password, HttpStatusCode.Accepted);
        await Post(client, TypedEmail, Password, HttpStatusCode.Accepted);
        await Post(client, Email, "short", HttpStatusCode.BadRequest);
        await Post(client, TypedEmail, Email, HttpStatusCode.BadRequest);
        await Post(client, Email, Password + new string('a', 1024), HttpStatusCode.BadRequest);
        await PostTruncatedBody(client);
    }

    private static async Task Post(HttpClient client, string email, string password, HttpStatusCode expected)
    {
        using var response = await client.PostAsJsonAsync(Registrations, new { email, password });
        response.StatusCode.ShouldBe(expected);
    }

    private static async Task PostTruncatedBody(HttpClient client)
    {
        var body = $$"""{"email":"{{Email}}","password":"{{Password}}",""";
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Registrations, content);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static List<string> CapturedTexts(GameOverFactory factory)
    {
        var records = factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();
        ShouldCoverTheInterestingRecords(records);
        return [.. records.SelectMany(LogCapture.Texts)];
    }

    // Without these the test could pass only because nothing relevant was captured.
    private static void ShouldCoverTheInterestingRecords(IReadOnlyList<FakeLogRecord> records)
    {
        records.ShouldContain(record =>
            record.Level <= LogLevel.Debug && LogCapture.IsFrom(record, "Microsoft.AspNetCore")
        );
        records.ShouldContain(record =>
            record.Level <= LogLevel.Debug && LogCapture.IsFrom(record, "Microsoft.EntityFramework")
        );
        records.ShouldContain(record => record.Level == LogLevel.Error && record.Exception != null);
        records.ShouldContain(record => record.Message.Contains("RegisterParentCommand", StringComparison.Ordinal));
    }
}
