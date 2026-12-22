using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Host.IntegrationTests.Identity.Parents;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Identity;

// A migrated database, a test issuer, fake logging, and probe endpoints. A host for one token kind adds its own
// services and probes through Build.
internal abstract class TokenTestHost : IAsyncDisposable
{
    public const string ParentOnly = "/test/parent-only";
    public const string VerifiedParentOnly = "/test/verified-parent-only";

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    // Generated on first pairing, so a host that never pairs a device does not pay for the key.
    private readonly Lazy<string> _publicKey = new(() =>
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    });

    protected TokenTestHost(HostParts parts)
    {
        Database = parts.Database;
        Issuer = parts.Issuer;
        Factory = parts.Factory;
        Client = parts.Factory.CreateClient();
    }

    public MigratedDatabase Database { get; }

    public TestIssuer Issuer { get; }

    public GameOverFactory Factory { get; }

    public HttpClient Client { get; }

    public string PublicKey => _publicKey.Value;

    public async Task<TestParent> CreateParent()
    {
        var token = Issuer.Issue(Guid.NewGuid().ToString());
        using var response = await Send(new HttpRequestMessage(HttpMethod.Post, "/api/v1/parents"), token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var parent = await response.Content.ReadFromJsonAsync<ParentTestResponse>(Cancellation);
        return new TestParent(parent.ShouldNotBeNull().ParentId, token);
    }

    public async Task<TestDevice> CreateDevice(Guid familyId, Guid? existingId = null)
    {
        var deviceId = existingId ?? Guid.NewGuid();
        await Pair(deviceId, familyId);
        var token = Issuer.IssueDevice(FakeMachineIdentityProvider.Subject(deviceId), familyId);
        return new TestDevice(deviceId, token);
    }

    public async Task<DeviceIdentityModel> Pair(Guid deviceId, Guid familyId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var request = new CreateDeviceIdentityRequest(deviceId, familyId, PublicKey, DateTimeOffset.MaxValue);
        var result = await identities.Create(request, Cancellation);
        return result.Value.ShouldBeOfType<DeviceIdentityModel>();
    }

    public async Task Unpair(Guid deviceId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Deactivate(deviceId, Cancellation);
        result.Value.ShouldBeOfType<DeviceIdentityDeactivated>();
    }

    // Sends one request with its own bearer token and disposes the request. Never touches the default headers of Client.
    public async Task<HttpResponseMessage> Send(HttpRequestMessage request, string token)
    {
        using (request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await Client.SendAsync(request, Cancellation);
        }
    }

    public void UseToken(string token) =>
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public void ClearLogs() => Factory.Services.GetRequiredService<FakeLogCollector>().Clear();

    public IReadOnlyList<FakeLogRecord> Logs() => Factory.Services.GetRequiredService<FakeLogCollector>().GetSnapshot();

    public IReadOnlyList<string> LogTexts() => [.. Logs().SelectMany(LogCapture.Texts)];

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        Issuer.Dispose();
    }

    protected static void MapParentOnly(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(ParentOnly, () => TypedResults.Ok()).RequireAuthorization(ParentPolicies.ParentAccount);

    protected static void MapVerifiedParentOnly(IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapGet(VerifiedParentOnly, () => TypedResults.Ok())
            .RequireAuthorization(ParentPolicies.VerifiedParent);

    protected static async Task<HostParts> Build(
        Action<IServiceCollection> configure,
        Action<IEndpointRouteBuilder> mapProbes,
        IReadOnlyDictionary<string, string?>? settings = null
    )
    {
        var database = await MigratedDatabase.Create();
        var issuer = new TestIssuer();
        var factory = new GameOverFactory(
            database.ConnectionString,
            services =>
            {
                services.UseIdentityProviderHandler(() => issuer.Handler);
                services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
                services.AddSingleton<IStartupFilter>(new ProbeStartupFilter(mapProbes));
                services.Replace(ServiceDescriptor.Singleton<IMachineIdentities>(new FakeMachineIdentityProvider()));
                configure(services);
            },
            settings
        );
        return new HostParts(database, issuer, factory);
    }

    protected sealed record HostParts(MigratedDatabase Database, TestIssuer Issuer, GameOverFactory Factory);
}

internal sealed record TestParent(Guid ParentId, string Token);

internal sealed record TestDevice(Guid DeviceId, string Token);
