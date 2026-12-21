using System.Net;
using GameOver.Windows.Application.Bootstrap;
using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Http;
using GameOver.Windows.Infrastructure.Server;
using GameOver.Windows.IntegrationTests.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.IntegrationTests.Http;

public class ApiClientTests
{
    private const string BaseUrl = "http://localhost:5080";
    private const string ExternalClient = "external";

    [TestCase(HttpStatusCode.OK, 200)]
    [TestCase(HttpStatusCode.ServiceUnavailable, 503)]
    public async Task Send_ReturnsReplied_WhenServerAnswers(HttpStatusCode statusCode, int expected)
    {
        // Arrange
        var stub = new StubServerHandler().RespondWith(statusCode);
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var result = await ServerApi(provider).Send(Request("api/v1/things"), Token);

        // Assert
        result.Value.ShouldBe(new ApiReplied(expected));
    }

    [TestCase("http://localhost:5080")]
    [TestCase("http://localhost:5080/")]
    public async Task Send_RequestsPathUnderBaseAddress_WhenBaseAddressHasTrailingSlashOrNot(string baseUrl)
    {
        // Arrange
        var stub = new StubServerHandler();
        await using var provider = BuildProvider(stub, baseUrl);

        // Act
        await ServerApi(provider).Send(Request("api/v1/things"), Token);

        // Assert
        stub.Requests.ShouldHaveSingleItem().ShouldBe(new Uri("http://localhost:5080/api/v1/things"));
    }

    [Test]
    public async Task Send_TagsRequestWithOperation_WhenRequestIsValid()
    {
        // Arrange
        var stub = new StubServerHandler();
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        await ServerApi(provider).Send(Request("api/v1/things"), Token);

        // Assert
        stub.Operations.ShouldHaveSingleItem().ShouldBe("things.get");
    }

    [Test]
    public async Task Send_ReturnsConnectionFailed_WhenRequestThrows()
    {
        // Arrange
        var stub = new StubServerHandler().Throw(new HttpRequestException("refused"));
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var result = await ServerApi(provider).Send(Request("api/v1/things"), Token);

        // Assert
        result.Value.ShouldBe(new ApiUnavailable(ApiUnavailableReason.ConnectionFailed));
    }

    [Test]
    public async Task Send_ReturnsTimeout_WhenServerDoesNotAnswer()
    {
        // Arrange
        var stub = new StubServerHandler().Hang();
        await using var provider = BuildProvider(stub, BaseUrl, services =>
            services.AddHttpClient(ServerHttpClient.Name, client => client.Timeout = TimeSpan.FromMilliseconds(200))
        );

        // Act
        var result = await ServerApi(provider).Send(Request("api/v1/things"), Token);

        // Assert
        result.Value.ShouldBe(new ApiUnavailable(ApiUnavailableReason.Timeout));
    }

    [Test]
    public async Task Send_ThrowsOperationCanceled_WhenCallerCancels()
    {
        // Arrange
        var stub = new StubServerHandler().Hang();
        await using var provider = BuildProvider(stub, BaseUrl);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        source.CancelAfter(TimeSpan.FromMilliseconds(100));

        // Act
        var send = ServerApi(provider).Send(Request("api/v1/things"), source.Token);

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => send);
    }

    [TestCase("http://evil.example.org/api/v1/things")]
    [TestCase("/api/v1/things")]
    public async Task Send_ThrowsArgumentException_WhenClientHasBaseAddressAndUriIsNotRelativePath(string uri)
    {
        // Arrange
        var stub = new StubServerHandler();
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var send = ServerApi(provider).Send(Request(uri), Token);

        // Assert
        await Should.ThrowAsync<ArgumentException>(() => send);
        stub.Requests.ShouldBeEmpty();
    }

    [Test]
    public async Task Send_RequestsAbsoluteUri_WhenClientHasNoBaseAddress()
    {
        // Arrange
        var stub = new StubServerHandler();
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        await ExternalApi(provider).Send(Request("https://idp.example.org/oauth/v2/token"), Token);

        // Assert
        stub.Requests.ShouldHaveSingleItem().ShouldBe(new Uri("https://idp.example.org/oauth/v2/token"));
    }

    [Test]
    public async Task Send_ThrowsArgumentException_WhenClientHasNoBaseAddressAndUriIsRelative()
    {
        // Arrange
        var stub = new StubServerHandler();
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var send = ExternalApi(provider).Send(Request("oauth/v2/token"), Token);

        // Assert
        await Should.ThrowAsync<ArgumentException>(() => send);
        stub.Requests.ShouldBeEmpty();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static IApiClient ServerApi(IServiceProvider provider) =>
        provider.GetRequiredKeyedService<IApiClient>(ServerHttpClient.Name);

    private static IApiClient ExternalApi(IServiceProvider provider) =>
        provider.GetRequiredKeyedService<IApiClient>(ExternalClient);

    private static ApiRequest Request(string uri) =>
        new()
        {
            Method = HttpMethod.Get,
            Uri = new Uri(uri, UriKind.RelativeOrAbsolute),
            Operation = "things.get",
        };

    private static ServiceProvider BuildProvider(
        StubServerHandler stub,
        string baseUrl,
        Action<IServiceCollection>? configure = null
    )
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:BaseUrl"] = baseUrl })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWindowsApplication(configuration, ServerAddressPolicy.AllowHttp);
        services.AddWindowsInfrastructure(Path.Combine(Path.GetTempPath(), "gameover-unused"));
        services.AddApiClient(ExternalClient);
        services.AddHttpClient(ServerHttpClient.Name).ConfigurePrimaryHttpMessageHandler(() => stub);
        services.AddHttpClient(ExternalClient).ConfigurePrimaryHttpMessageHandler(() => stub);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
