using System.Security.Claims;
using System.Security.Cryptography;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

internal sealed class DeviceTokenTestHost : TokenTestHost
{
    public const string DeviceOnly = "/test/device-only";
    public const string ParentAndDevice = "/test/parent-and-device";

    private readonly string _publicKey;

    private DeviceTokenTestHost(HostParts parts)
        : base(parts)
    {
        using var rsa = RSA.Create(2048);
        _publicKey = rsa.ExportSubjectPublicKeyInfoPem();
    }

    public static async Task<DeviceTokenTestHost> Create(Action<IServiceCollection>? configure = null) =>
        new(await Build(services => Configure(services, configure), MapProbes));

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

    public void ShouldNotLogAny(IEnumerable<string> values)
    {
        var texts = string.Join('\n', LogTexts());
        values.ShouldAllBe(value => !texts.Contains(value, StringComparison.Ordinal));
    }

    private static void Configure(IServiceCollection services, Action<IServiceCollection>? configure)
    {
        services.Replace(ServiceDescriptor.Singleton<IMachineIdentities>(new FakeMachineIdentityProvider()));
        configure?.Invoke(services);
    }

    private static void MapProbes(IEndpointRouteBuilder endpoints)
    {
        endpoints
            .MapGet(DeviceOnly, (ClaimsPrincipal user) => TypedResults.Ok(ToResponse(user)))
            .RequireAuthorization(DevicePolicies.DeviceToken);
        MapParentOnly(endpoints);
        endpoints
            .MapGet(ParentAndDevice, () => TypedResults.Ok())
            .RequireAuthorization(ParentPolicies.ParentAccount, DevicePolicies.DeviceToken);
    }

    private static DeviceTestResponse ToResponse(ClaimsPrincipal user) => new(user.DeviceId, user.DeviceFamilyId);
}

internal sealed record DeviceTestResponse(Guid? DeviceId, Guid? FamilyId);
