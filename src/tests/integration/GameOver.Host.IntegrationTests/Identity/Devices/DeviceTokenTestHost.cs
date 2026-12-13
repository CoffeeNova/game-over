using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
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

namespace GameOver.Host.IntegrationTests.Identity.Devices;

internal sealed class DeviceTokenTestHost : IAsyncDisposable
{
    public const string DeviceOnly = "/test/device-only";
    public const string ParentOnly = "/test/parent-only";
    public const string ParentAndDevice = "/test/parent-and-device";

    private readonly string _publicKey;

    private DeviceTokenTestHost(TestIssuer issuer, GameOverFactory factory)
    {
        using var rsa = RSA.Create(2048);
        _publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        Issuer = issuer;
        Factory = factory;
        Client = factory.CreateClient();
    }

    public TestIssuer Issuer { get; }

    public GameOverFactory Factory { get; }

    public HttpClient Client { get; }

    public static async Task<DeviceTokenTestHost> Create(Action<IServiceCollection>? configure = null)
    {
        var database = await MigratedDatabase.Create();
        var issuer = new TestIssuer();
        var provider = new FakeMachineIdentityProvider();
        var factory = new GameOverFactory(database.ConnectionString, services =>
        {
            services.UseIdentityProviderHandler(() => issuer.Handler);
            services.Replace(ServiceDescriptor.Singleton<IMachineIdentities>(provider));
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            services.AddTransient<IStartupFilter, DeviceProbeFilter>();
            configure?.Invoke(services);
        });
        return new DeviceTokenTestHost(issuer, factory);
    }

    public async Task<DeviceIdentityModel> Pair(Guid deviceId, Guid familyId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var request = new CreateDeviceIdentityRequest(deviceId, familyId, _publicKey);
        var result = await identities.Create(request, CancellationToken.None);
        return result.Value.ShouldBeOfType<DeviceIdentityModel>();
    }

    public async Task Unpair(Guid deviceId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Deactivate(deviceId, CancellationToken.None);
        result.Value.ShouldBeOfType<DeviceIdentityDeactivated>();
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

    private sealed class DeviceProbeFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseRouting();
                app.UseAuthorization();
                app.UseEndpoints(MapProbes);
            };

        private static void MapProbes(IEndpointRouteBuilder endpoints)
        {
            endpoints
                .MapGet(DeviceOnly, (ClaimsPrincipal user) => TypedResults.Ok(ToResponse(user)))
                .RequireAuthorization(DevicePolicies.DeviceToken);
            endpoints.MapGet(ParentOnly, () => TypedResults.Ok()).RequireAuthorization(ParentPolicies.ParentAccount);
            endpoints
                .MapGet(ParentAndDevice, () => TypedResults.Ok())
                .RequireAuthorization(ParentPolicies.ParentAccount, DevicePolicies.DeviceToken);
        }

        private static DeviceTestResponse ToResponse(ClaimsPrincipal user) => new(user.DeviceId, user.DeviceFamilyId);
    }
}

internal sealed record DeviceTestResponse(Guid? DeviceId, Guid? FamilyId);
