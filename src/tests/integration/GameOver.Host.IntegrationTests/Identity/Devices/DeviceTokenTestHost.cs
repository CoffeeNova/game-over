using System.Security.Claims;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

internal sealed class DeviceTokenTestHost : TokenTestHost
{
    public const string DeviceOnly = "/test/device-only";
    public const string ParentAndDevice = "/test/parent-and-device";

    private DeviceTokenTestHost(HostParts parts)
        : base(parts) { }

    public static async Task<DeviceTokenTestHost> Create(Action<IServiceCollection>? configure = null) =>
        new(await Build(services => configure?.Invoke(services), MapProbes));

    public void ShouldNotLogAny(IEnumerable<string> values)
    {
        var texts = string.Join('\n', LogTexts());
        values.ShouldAllBe(value => !texts.Contains(value, StringComparison.Ordinal));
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
