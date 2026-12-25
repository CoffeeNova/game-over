using System.Net;
using System.Text.Json;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace GameOver.BuildingBlocks.UnitTests.Http;

public sealed class ApiClientTests
{
    private static readonly Uri _endpoint = new("https://p.test/v2/users/subject-123?q=secret-query");

    private const string BearerToken = "secret-token";

    [Test]
    public async Task Send_ReturnsStatus_WhenResponseIsSuccess()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.NoContent));

        // Act
        var status = await client.Send(Request(HttpMethod.Get), CancellationToken.None);

        // Assert
        status.ShouldBe(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task Send_ReturnsStatus_WhenStatusIsAccepted()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.NotFound));
        var request = Request(HttpMethod.Get) with { AcceptedStatuses = [HttpStatusCode.NotFound] };

        // Act
        var status = await client.Send(request, CancellationToken.None);

        // Assert
        status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Send_ThrowsExternalApiException_WhenStatusIsUnexpected()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.BadRequest, "secret-body"));
        var request = Request(HttpMethod.Post) with { BearerToken = BearerToken };

        // Act
        var exception = await Should.ThrowAsync<ExternalApiException>(() =>
            client.Send(request, CancellationToken.None)
        );

        // Assert
        exception.Client.ShouldBe("test");
        exception.Method.ShouldBe(HttpMethod.Post);
        exception.Operation.ShouldBe("test.op");
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        exception.Message.ShouldNotContain("secret-body");
        exception.Message.ShouldNotContain(BearerToken);
        exception.Message.ShouldNotContain("subject-123");
        exception.Message.ShouldNotContain("secret-query");
    }

    [Test]
    public async Task Send_ThrowsExternalApiException_WhenNetworkFails()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Throw(() => new HttpRequestException("connection refused")));

        // Act
        var exception = await Should.ThrowAsync<ExternalApiException>(() =>
            client.Send(Request(HttpMethod.Post), CancellationToken.None)
        );

        // Assert
        exception.InnerException.ShouldBeOfType<HttpRequestException>();
        exception.StatusCode.ShouldBeNull();
    }

    [Test]
    public async Task Send_ThrowsExternalApiException_WhenAttemptTimesOut()
    {
        // Arrange
        var stub = new StubHandler().Run(async cancellationToken =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage();
        });
        var client = CreateClient(stub, options => options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(50));

        // Act
        var action = () => client.Send(Request(HttpMethod.Post), CancellationToken.None);

        // Assert
        await Should.ThrowAsync<ExternalApiException>(action);
    }

    [Test]
    public async Task SendT_ThrowsExternalApiException_WhenBodyStallsAfterHeaders()
    {
        // Arrange
        var stub = new StubHandler().Run(_ =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) }
            )
        );
        var client = CreateClient(stub, options =>
        {
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(1);
            options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(500);
        });

        // Act
        var action = () =>
            client.Send(Request(HttpMethod.Post), TestJsonContext.Default.TestPayload, CancellationToken.None);

        // Assert
        await Should.ThrowAsync<ExternalApiException>(action().WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Test]
    public async Task Send_ThrowsOperationCanceled_WhenCallerCancels()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.OK));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var token = cancellation.Token;

        // Act
        var action = () => client.Send(Request(HttpMethod.Get), token);

        // Assert
        var exception = await Should.ThrowAsync<OperationCanceledException>(action);
        exception.CancellationToken.ShouldBe(token);
    }

    [Test]
    public async Task Send_SendsJsonContent_WhenRequestHasJson()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.OK);
        var content = ApiContent.Json(new TestPayload("x"), TestJsonContext.Default.TestPayload);

        // Act
        await CreateClient(stub).Send(Request(HttpMethod.Post) with { Content = content }, CancellationToken.None);

        // Assert
        stub.Requests.ShouldHaveSingleItem().Body.ShouldBe("""{"name":"x"}""");
        stub.Requests[0].ContentType.ShouldStartWith("application/json");
    }

    [Test]
    public async Task Send_SendsFormContent_WhenRequestHasForm()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.OK);
        var content = ApiContent.Form([new("a", "1"), new("b", "2")]);

        // Act
        await CreateClient(stub).Send(Request(HttpMethod.Post) with { Content = content }, CancellationToken.None);

        // Assert
        stub.Requests.ShouldHaveSingleItem().Body.ShouldBe("a=1&b=2");
        stub.Requests[0].ContentType.ShouldBe("application/x-www-form-urlencoded");
    }

    [Test]
    public async Task Send_SendsEmptyJsonObject_WhenRequestHasEmptyJsonObject()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.OK);
        var request = Request(HttpMethod.Post) with { Content = ApiContent.EmptyJsonObject };

        // Act
        await CreateClient(stub).Send(request, CancellationToken.None);

        // Assert
        stub.Requests.ShouldHaveSingleItem().Body.ShouldBe("{}");
        stub.Requests[0].ContentType.ShouldBe("application/json; charset=utf-8");
    }

    [Test]
    public async Task Send_SendsBearerToken_WhenRequestHasToken()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.OK);
        var request = Request(HttpMethod.Get) with { BearerToken = BearerToken };

        // Act
        await CreateClient(stub).Send(request, CancellationToken.None);

        // Assert
        stub.Requests.ShouldHaveSingleItem().Authorization.ShouldBe("Bearer secret-token");
    }

    [Test]
    public async Task Send_ThrowsArgumentException_WhenUriIsRelative()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.OK));
        var request = Request(HttpMethod.Get) with { Uri = new Uri("/relative", UriKind.Relative) };

        // Act
        var action = () => client.Send(request, CancellationToken.None);

        // Assert
        await Should.ThrowAsync<ArgumentException>(action);
    }

    [Test]
    public async Task SendT_ReturnsBody_WhenJsonIsValid()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.OK, """{"name":"x"}"""));

        // Act
        var payload = await client.Send(
            Request(HttpMethod.Get),
            TestJsonContext.Default.TestPayload,
            CancellationToken.None
        );

        // Assert
        payload.ShouldBe(new TestPayload("x"));
    }

    [Test]
    public async Task SendT_ThrowsExternalApiException_WhenJsonIsInvalid()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.OK, "{"));

        // Act
        var exception = await Should.ThrowAsync<ExternalApiException>(() =>
            client.Send(Request(HttpMethod.Get), TestJsonContext.Default.TestPayload, CancellationToken.None)
        );

        // Assert
        exception.InnerException.ShouldBeOfType<JsonException>();
    }

    [Test]
    public async Task SendT_ThrowsExternalApiException_WhenBodyIsNull()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.OK, "null"));

        // Act
        var action = () =>
            client.Send(Request(HttpMethod.Get), TestJsonContext.Default.TestPayload, CancellationToken.None);

        // Assert
        await Should.ThrowAsync<ExternalApiException>(action);
    }

    [Test]
    public async Task SendT_ThrowsArgumentException_WhenAcceptedStatusesAreSet()
    {
        // Arrange
        var client = CreateClient(new StubHandler().Respond(HttpStatusCode.OK, "{}"));
        var request = Request(HttpMethod.Get) with { AcceptedStatuses = [HttpStatusCode.NotFound] };

        // Act
        var action = () => client.Send(request, TestJsonContext.Default.TestPayload, CancellationToken.None);

        // Assert
        await Should.ThrowAsync<ArgumentException>(action);
    }

    private static ApiRequest Request(HttpMethod method) =>
        new()
        {
            Method = method,
            Uri = _endpoint,
            Operation = "test.op",
        };

    private static IApiClient CreateClient(StubHandler stub, Action<HttpStandardResilienceOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services
            .AddApiClient("test", options =>
            {
                options.Retry.Delay = TimeSpan.Zero;
                configure?.Invoke(options);
            })
            .ConfigurePrimaryHttpMessageHandler(() => stub);
        return services.BuildServiceProvider().GetRequiredKeyedService<IApiClient>("test");
    }

    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
