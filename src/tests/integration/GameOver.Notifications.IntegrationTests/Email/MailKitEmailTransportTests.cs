using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using GameOver.Notifications.Application.Email;
using GameOver.Notifications.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace GameOver.Notifications.IntegrationTests.Email;

public sealed class MailKitEmailTransportTests
{
    private const string Image =
        "axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d";

    private const int SmtpPort = 1025;
    private const int ApiPort = 8025;
    private const string AllowedAddress = "allowed@example.test";
    private const string RejectedAddress = "probe@example.com";

    private static readonly HttpClient _http = new();

    private IContainer? _mailpit;

    [OneTimeSetUp]
    public async Task StartMailpit()
    {
        _mailpit = new ContainerBuilder(Image)
            .WithPortBinding(SmtpPort, true)
            .WithPortBinding(ApiPort, true)
            .WithCommand("--smtp-allowed-recipients", @"^allowed@example\.test$")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(ApiPort)))
            .Build();
        await _mailpit.StartAsync();
    }

    [OneTimeTearDown]
    public async Task StopMailpit()
    {
        if (_mailpit is not null)
            await _mailpit.DisposeAsync();
    }

    [Test]
    public async Task Send_DeliversMultipartMessage()
    {
        // Arrange
        var transport = CreateTransport();
        var content = new RenderedEmail("Verify your email", "Plain text body", "<p>HTML body</p>");

        // Act
        await transport.Send(AllowedAddress, content, CancellationToken.None);

        // Assert
        var message = await GetOnlyMessage();
        message.GetProperty("Subject").GetString().ShouldBe("Verify your email");
        message.GetProperty("To")[0].GetProperty("Address").GetString().ShouldBe(AllowedAddress);
        message.GetProperty("Text").GetString().ShouldNotBeNull().ShouldContain("Plain text body");
        message.GetProperty("HTML").GetString().ShouldNotBeNull().ShouldContain("<p>HTML body</p>");
    }

    [Test]
    public async Task Send_ThrowsTransportExceptionWithoutAddress_WhenServerRejectsRecipient()
    {
        // Arrange
        var transport = CreateTransport();
        var content = new RenderedEmail("Subject", "Text", "<p>Html</p>");

        // Act
        var exception = await Should.ThrowAsync<EmailTransportException>(() =>
            transport.Send(RejectedAddress, content, CancellationToken.None)
        );

        // Assert
        exception.Message.ShouldNotContain("probe@");
        exception.ToString().ShouldNotContain("probe@");
        exception.StatusCode.ShouldNotBeNull();
    }

    private MailKitEmailTransport CreateTransport()
    {
        var container = _mailpit ?? throw new InvalidOperationException("Mailpit is not running.");
        var options = new SmtpOptions
        {
            Host = container.Hostname,
            Port = container.GetMappedPublicPort(SmtpPort),
            Security = SmtpSecurity.None,
            SenderAddress = "no-reply@example.test",
        };
        return new MailKitEmailTransport(Options.Create(options));
    }

    private async Task<JsonElement> GetOnlyMessage()
    {
        var container = _mailpit ?? throw new InvalidOperationException("Mailpit is not running.");
        var api = $"http://{container.Hostname}:{container.GetMappedPublicPort(ApiPort)}/api/v1";
        var list = JsonElement.Parse(await _http.GetStringAsync(new Uri($"{api}/messages")));
        var messages = list.GetProperty("messages");
        messages.GetArrayLength().ShouldBe(1);
        var id = messages[0].GetProperty("ID").GetString();
        return JsonElement.Parse(await _http.GetStringAsync(new Uri($"{api}/message/{id}")));
    }
}
