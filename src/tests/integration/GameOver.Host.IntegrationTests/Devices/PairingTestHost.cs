using System.Net;
using System.Text.Json.Nodes;
using System.Threading.RateLimiting;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.RateLimiting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

internal sealed class PairingTestHost : TokenTestHost
{
    public const string Requests = "/api/v1/devices/pairing-requests";
    public const string CapacitySetting = "Devices:Pairing:MaxPending";
    public const string SampleOs = "Pairing test Windows 11";
    public const string SampleVersion = "1.2.3-pairing-test";
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private PairingTestHost(HostParts parts, FakeTimeProvider clock)
        : base(parts)
    {
        Clock = clock;
    }

    public FakeTimeProvider Clock { get; }

    public static Task<PairingTestHost> CreateWithGlobalLimiter(PartitionedRateLimiter<HttpContext> limiter) =>
        Create(configure: services =>
            services.Configure<RateLimiterOptions>(options => options.GlobalLimiter = limiter)
        );

    public static async Task<PairingTestHost> Create(
        string? maxPending = null,
        Action<IServiceCollection>? configure = null
    )
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero));
        Dictionary<string, string?>? settings = maxPending is null ? null : new() { [CapacitySetting] = maxPending };
        var parts = await Build(services => Configure(services, clock, configure), _ => { }, settings);
        // Server request-body size limits are enforced by Kestrel rather than the in-process TestServer.
        parts.Factory.UseKestrel(0);
        return new PairingTestHost(parts, clock);
    }

    public JsonObject ValidRequest() =>
        new()
        {
            ["publicKey"] = PublicKey,
            ["osVersion"] = SampleOs,
            ["clientVersion"] = SampleVersion,
        };

    public Task<HttpResponseMessage> Start(string remoteAddress, JsonObject? body = null) =>
        Post(remoteAddress, JsonContent.Create(body ?? ValidRequest()));

    public async Task<HttpResponseMessage> Post(string remoteAddress, HttpContent content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Requests);
        request.Content = content;
        request.Headers.Add(RemoteAddressStartupFilter.Header, remoteAddress);
        return await Client.SendAsync(request, Cancellation);
    }

    public async Task FillStartQuota(Func<int, string> remoteAddress)
    {
        for (var index = 0; index < 20; index++)
        {
            using var response = await Start(remoteAddress(index));
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
    }

    public async Task<long> CountPairings()
    {
        await using var connection = new NpgsqlConnection(Database.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM devices.pairings", connection);
        var count = await command.ExecuteScalarAsync(Cancellation);
        return count.ShouldBeOfType<long>();
    }

    private static void Configure(
        IServiceCollection services,
        FakeTimeProvider clock,
        Action<IServiceCollection>? configure
    )
    {
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IStartupFilter, RemoteAddressStartupFilter>();
        services.AddScoped<IPairingCompensator, PairingCompensator>();
        services.AddSingleton<FakePairingRevocationPlan>();
        services.AddScoped<IPairingIdentityRevoker, FakePairingRevoker>();
        configure?.Invoke(services);
    }
}
