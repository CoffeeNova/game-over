using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly.CircuitBreaker;

namespace GameOver.BuildingBlocks.UnitTests.Http;

public sealed class ApiClientResilienceTests
{
    private static readonly Uri _endpoint = new("https://p.test/v2/resource");

    [Test]
    public async Task Send_Retries_WhenGetFailsTransiently()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);
        using var provider = BuildProvider([("test", stub, null)]);

        // Act
        var status = await Client(provider, "test").Send(Request(HttpMethod.Get), CancellationToken.None);

        // Assert
        status.ShouldBe(HttpStatusCode.OK);
        stub.Requests.Count.ShouldBe(2);
    }

    [Test]
    public async Task Send_Retries_WhenDeleteFailsTransiently()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);
        using var provider = BuildProvider([("test", stub, null)]);

        // Act
        var status = await Client(provider, "test").Send(Request(HttpMethod.Delete), CancellationToken.None);

        // Assert
        status.ShouldBe(HttpStatusCode.OK);
        stub.Requests.Count.ShouldBe(2);
    }

    [Test]
    public async Task Send_SendsOnce_WhenPostIsNotRetryable()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);
        using var provider = BuildProvider([("test", stub, null)]);
        var client = Client(provider, "test");

        // Act
        var action = () => client.Send(Request(HttpMethod.Post), CancellationToken.None);

        // Assert
        var exception = await Should.ThrowAsync<ExternalApiException>(action);
        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        stub.Requests.Count.ShouldBe(1);
    }

    [Test]
    public async Task Send_Retries_WhenPostIsRetryable()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);
        using var provider = BuildProvider([("test", stub, null)]);
        var request = Request(HttpMethod.Post) with { Retryable = true };

        // Act
        var status = await Client(provider, "test").Send(request, CancellationToken.None);

        // Assert
        status.ShouldBe(HttpStatusCode.OK);
        stub.Requests.Count.ShouldBe(2);
    }

    [Test]
    public async Task RawClient_Retries_WhenGetFailsTransiently()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);
        using var provider = BuildProvider([("test", stub, null)]);
        using var raw = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        // Act
        using var response = await raw.GetAsync(_endpoint);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        stub.Requests.Count.ShouldBe(2);
    }

    [Test]
    public async Task Send_KeepsOtherClientWorking_WhenCircuitOfOneClientIsOpen()
    {
        // Arrange
        var failing = new StubHandler().Respond(HttpStatusCode.ServiceUnavailable);
        var healthy = new StubHandler().Respond(HttpStatusCode.OK);
        using var provider = BuildProvider([("a", failing, OpenQuickly), ("b", healthy, null)]);
        var clientA = Client(provider, "a");

        // Act
        await OpenCircuit(clientA);
        var status = await Client(provider, "b").Send(Request(HttpMethod.Post), CancellationToken.None);

        // Assert
        status.ShouldBe(HttpStatusCode.OK);
    }

    private static void OpenQuickly(HttpStandardResilienceOptions options)
    {
        options.CircuitBreaker.MinimumThroughput = 2;
        options.CircuitBreaker.FailureRatio = 0.5;
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
    }

    private static async Task OpenCircuit(IApiClient client)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var exception = await Should.ThrowAsync<ExternalApiException>(() =>
                client.Send(Request(HttpMethod.Post), CancellationToken.None)
            );
            if (exception.InnerException is BrokenCircuitException)
                return;
        }

        throw new ShouldAssertException("The circuit did not open.");
    }

    private static ApiRequest Request(HttpMethod method) =>
        new()
        {
            Method = method,
            Uri = _endpoint,
            Operation = "test.op",
        };

    private static IApiClient Client(ServiceProvider provider, string name) =>
        provider.GetRequiredKeyedService<IApiClient>(name);

    private static ServiceProvider BuildProvider(
        IEnumerable<(string Name, StubHandler Stub, Action<HttpStandardResilienceOptions>? Configure)> clients
    )
    {
        var services = new ServiceCollection();
        foreach (var (name, stub, configure) in clients)
        {
            services
                .AddApiClient(name, options =>
                {
                    options.Retry.Delay = TimeSpan.Zero;
                    configure?.Invoke(options);
                })
                .ConfigurePrimaryHttpMessageHandler(() => stub);
        }

        return services.BuildServiceProvider();
    }
}
