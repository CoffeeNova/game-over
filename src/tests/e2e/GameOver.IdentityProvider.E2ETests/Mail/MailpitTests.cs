using System.Net;
using System.Text;

namespace GameOver.IdentityProvider.E2ETests.Mail;

public sealed class MailpitTests
{
    private const string TwoMessages = """
        {"total":2,"unread":2,"count":2,"messages_count":2,"messages_unread":2,"start":0,"tags":[],"messages":[
          {"ID":"old","To":[{"Name":"","Address":"test@example.com"}],"Created":"2026-01-01T00:00:00Z"},
          {"ID":"new","To":[{"Name":"","Address":"test@example.com"}],"Created":"2026-01-02T00:00:00Z"}]}
        """;

    [Test]
    public void ExtractCode_ReturnsCode_WhenTextIsZitadelVerificationEmail()
    {
        // Arrange
        const string Text = "Verify ( http://localhost:8080/ui/v2/login/verify?code=A1b2C3&userId=123 )";

        // Act
        var code = Mailpit.ExtractCode(Text);

        // Assert
        code.ShouldBe("A1b2C3");
    }

    [Test]
    public void ExtractCode_Throws_WhenTextHasNoCode()
    {
        // Act
        var error = Should.Throw<InvalidOperationException>(() => Mailpit.ExtractCode("No verification link."));

        // Assert
        error.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task WaitForMessage_ReturnsNewestMessageToAddress_WhenSearchFindsTwo()
    {
        // Arrange
        var handler = new MailHandler(TwoMessages);
        var mail = new Mailpit(new HttpClient(handler), new Uri("http://localhost:8025"));

        // Act
        var message = await mail.WaitForMessage("test@example.com", CancellationToken.None);

        // Assert
        handler.Query.ShouldBe("query=to:\"test@example.com\"");
        message.Id.ShouldBe("new");
        message.Text.ShouldBe("verification text");
    }

    [Test]
    public async Task WaitForMessage_Throws_WhenNoMessageArrivesInTime()
    {
        // Arrange
        var handler = new MailHandler("""{"total":0,"messages":[]}""");
        var mail = new Mailpit(
            new HttpClient(handler),
            new Uri("http://localhost:8025"),
            TimeSpan.FromMilliseconds(30)
        );

        // Act
        var error = await Should.ThrowAsync<TimeoutException>(() =>
            mail.WaitForMessage("test@example.com", CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("test@example.com");
    }

    [Test]
    public async Task WaitForMessageAfter_ReturnsNewestMessage_WhenCountExceedsKnownCount()
    {
        // Arrange
        var mail = new Mailpit(new HttpClient(new MailHandler(TwoMessages)), new Uri("http://localhost:8025"));

        // Act
        var message = await mail.WaitForMessageAfter("test@example.com", 1, CancellationToken.None);

        // Assert
        message.Id.ShouldBe("new");
    }

    [Test]
    public async Task WaitForMessageAfter_Throws_WhenNoMessageBeyondKnownCountArrives()
    {
        // Arrange
        var mail = new Mailpit(
            new HttpClient(new MailHandler(TwoMessages)),
            new Uri("http://localhost:8025"),
            TimeSpan.FromMilliseconds(30)
        );

        // Act
        var error = await Should.ThrowAsync<TimeoutException>(() =>
            mail.WaitForMessageAfter("test@example.com", 2, CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("test@example.com");
    }

    [Test]
    public async Task WaitForMessageAfter_Throws_WhenKnownCountIsNegative()
    {
        // Arrange
        var mail = new Mailpit(new HttpClient(new MailHandler(TwoMessages)), new Uri("http://localhost:8025"));

        // Act
        var error = await Should.ThrowAsync<ArgumentOutOfRangeException>(() =>
            mail.WaitForMessageAfter("test@example.com", -1, CancellationToken.None)
        );

        // Assert
        error.ParamName.ShouldBe("knownCount");
    }

    private sealed class MailHandler : HttpMessageHandler
    {
        private readonly string _search;

        public MailHandler(string search)
        {
            _search = search;
        }

        public string? Query { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var uri = request.RequestUri!;
            var text =
                uri.AbsolutePath == "/api/v1/search" ? Search(uri) : """{"ID":"new","Text":"verification text"}""";
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(text, Encoding.UTF8, "application/json"),
                }
            );
        }

        private string Search(Uri uri)
        {
            Query = Uri.UnescapeDataString(uri.Query.TrimStart('?'));
            return _search;
        }
    }
}
