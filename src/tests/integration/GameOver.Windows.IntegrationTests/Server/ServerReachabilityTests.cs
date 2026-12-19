using System.Net;
using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.IntegrationTests.Server;

public class ServerReachabilityTests
{
    private const string BaseUrl = "http://localhost:5080";

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Check_ReturnsReachable_WhenServerAnswersOk()
    {
        // Arrange
        var stub = new StubServerHandler().RespondWith(HttpStatusCode.OK);
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var result = await provider.GetRequiredService<IServerReachability>().Check(Token);

        // Assert
        result.Value.ShouldBeOfType<ServerReachable>().StatusCode.ShouldBe(200);
    }

    [TestCase("http://localhost:5080")]
    [TestCase("http://localhost:5080/")]
    public async Task Check_RequestsHealthLive_WhenBaseUrlHasTrailingSlashOrNot(string baseUrl)
    {
        // Arrange
        var stub = new StubServerHandler();
        await using var provider = BuildProvider(stub, baseUrl);

        // Act
        await provider.GetRequiredService<IServerReachability>().Check(Token);

        // Assert
        stub.Requests.ShouldHaveSingleItem().ShouldBe(new Uri("http://localhost:5080/health/live"));
    }

    [Test]
    public async Task Check_ReturnsUnexpectedStatus_WhenServerAnswersServiceUnavailable()
    {
        // Arrange
        var stub = new StubServerHandler().RespondWith(HttpStatusCode.ServiceUnavailable);
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var result = await provider.GetRequiredService<IServerReachability>().Check(Token);

        // Assert
        result.Value.ShouldBe(new ServerUnreachable(ServerUnreachableReason.UnexpectedStatus, 503));
    }

    [Test]
    public async Task Check_ReturnsConnectionFailed_WhenRequestThrows()
    {
        // Arrange
        var stub = new StubServerHandler().Throw(new HttpRequestException("refused"));
        await using var provider = BuildProvider(stub, BaseUrl);

        // Act
        var result = await provider.GetRequiredService<IServerReachability>().Check(Token);

        // Assert
        result.Value.ShouldBe(new ServerUnreachable(ServerUnreachableReason.ConnectionFailed, null));
    }

    [Test]
    public async Task Check_ReturnsTimeout_WhenServerDoesNotAnswer()
    {
        // Arrange
        var stub = new StubServerHandler().Hang();
        await using var provider = BuildProvider(
            stub,
            BaseUrl,
            services =>
                services.AddHttpClient(
                    ServerHttpClient.Name,
                    client => client.Timeout = TimeSpan.FromMilliseconds(200)
                )
        );

        // Act
        var result = await provider.GetRequiredService<IServerReachability>().Check(Token);

        // Assert
        result.Value.ShouldBe(new ServerUnreachable(ServerUnreachableReason.Timeout, null));
    }

    [Test]
    public async Task Check_ThrowsOperationCanceled_WhenCallerCancels()
    {
        // Arrange
        var stub = new StubServerHandler().Hang();
        await using var provider = BuildProvider(stub, BaseUrl);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        source.CancelAfter(TimeSpan.FromMilliseconds(100));

        // Act
        var check = provider.GetRequiredService<IServerReachability>().Check(source.Token);

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => check);
    }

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
        services.AddWindowsInfrastructure(configuration, ServerAddressPolicy.AllowHttp);
        services.AddHttpClient(ServerHttpClient.Name).ConfigurePrimaryHttpMessageHandler(() => stub);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
