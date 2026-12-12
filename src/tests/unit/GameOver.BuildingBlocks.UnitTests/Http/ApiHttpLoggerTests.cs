using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.BuildingBlocks.UnitTests.Http;

public sealed class ApiHttpLoggerTests
{
    private static readonly string[] _secrets =
    [
        "subject-123",
        "secret-query",
        "secret-token",
        "secret-body",
        "secret-response",
    ];

    [Test]
    public async Task Send_LogsOperationAndStatus_WhenRequestSucceeds()
    {
        // Arrange
        using var provider = BuildProvider(new StubHandler().Respond(HttpStatusCode.OK));
        var request = Request(new Uri("https://p.test/v2/resource"));

        // Act
        await provider.GetRequiredKeyedService<ApiClient>("test").Send(request, CancellationToken.None);

        // Assert
        var records = provider.GetFakeLogCollector().GetSnapshot();
        records.ShouldContain(record => record.Message.Contains("test.op") && record.Message.Contains("200"));
    }

    [Test]
    public async Task Send_LogsWarning_WhenStatusIsUnexpected()
    {
        // Arrange
        using var provider = BuildProvider(new StubHandler().Respond(HttpStatusCode.InternalServerError));
        var request = Request(new Uri("https://p.test/v2/resource")) with { Method = HttpMethod.Post };

        // Act
        await Should.ThrowAsync<ExternalApiException>(() =>
            provider.GetRequiredKeyedService<ApiClient>("test").Send(request, CancellationToken.None)
        );

        // Assert
        var records = provider.GetFakeLogCollector().GetSnapshot();
        records.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("500"));
    }

    [Test]
    public async Task Send_LogsNoSecrets_WhenRequestHasThem()
    {
        // Arrange
        var stub = new StubHandler().Respond(HttpStatusCode.OK, "secret-response");
        using var provider = BuildProvider(stub);
        var request = Request(new Uri("https://p.test/v2/users/subject-123?q=secret-query")) with
        {
            Method = HttpMethod.Post,
            BearerToken = "secret-token",
            Content = ApiContent.Json(new TestPayload("secret-body"), TestJsonContext.Default.TestPayload),
        };

        // Act
        await provider.GetRequiredKeyedService<ApiClient>("test").Send(request, CancellationToken.None);

        // Assert
        var records = provider.GetFakeLogCollector().GetSnapshot();
        records.ShouldNotBeEmpty();
        foreach (var record in records)
            AssertNoSecrets(record);
    }

    [Test]
    public async Task Send_LogsPath_WhenRequestHasNoOperation()
    {
        // Arrange
        using var provider = BuildProvider(new StubHandler().Respond(HttpStatusCode.OK));
        using var raw = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        // Act
        using var response = await raw.GetAsync(new Uri("https://p.test/.well-known/openid-configuration"));

        // Assert
        var records = provider.GetFakeLogCollector().GetSnapshot();
        records.ShouldContain(record =>
            record.StructuredState != null
            && record.StructuredState.Any(pair =>
                pair.Key == "Operation" && pair.Value == "/.well-known/openid-configuration"
            )
        );
    }

    private static void AssertNoSecrets(FakeLogRecord record)
    {
        var texts = new List<string?> { record.Message, record.Exception?.Message };
        texts.AddRange(record.StructuredState?.SelectMany(pair => new[] { pair.Key, pair.Value }) ?? []);
        foreach (var secret in _secrets)
            texts.ShouldNotContain(text => text != null && text.Contains(secret));
    }

    private static ApiRequest Request(Uri uri) =>
        new()
        {
            Method = HttpMethod.Get,
            Uri = uri,
            Operation = "test.op",
        };

    private static ServiceProvider BuildProvider(StubHandler stub)
    {
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services
            .AddApiClient("test", options => options.Retry.Delay = TimeSpan.Zero)
            .ConfigurePrimaryHttpMessageHandler(() => stub);
        return services.BuildServiceProvider();
    }
}
