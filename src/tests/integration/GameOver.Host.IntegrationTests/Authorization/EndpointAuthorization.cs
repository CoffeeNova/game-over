using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;

namespace GameOver.Host.IntegrationTests.Authorization;

internal static class EndpointAuthorization
{
    private static readonly HashSet<string> _anonymousEndpoints =
    [
        "/health/live",
        "/health/ready",
        "/api/v1/devices/pairing-requests",
        "/api/v1/devices/pairing-requests/{pairingId:guid}",
    ];

    private const string StaticAssetFallbackPattern = "{**path:file}";
    private const string StaticAssetFallbackDisplayName = "Fallback {**path:file}";

    public static IReadOnlyList<string> Violations(IEnumerable<Endpoint> endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        return [.. endpoints.OfType<RouteEndpoint>().Select(Violation).OfType<string>()];
    }

    private static string? Violation(RouteEndpoint endpoint)
    {
        var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
        if (IsAllowedAnonymous(endpoint))
            return null;
        if (anonymous)
            return $"{endpoint.DisplayName}: anonymous but not allowlisted";

        var (parent, device) = Kinds(endpoint);
        if (parent && device)
            return $"{endpoint.DisplayName}: parent and device";

        return parent || device ? null : $"{endpoint.DisplayName}: no policy";
    }

    private static bool IsAllowedAnonymous(RouteEndpoint endpoint) =>
        _anonymousEndpoints.Contains(endpoint.RoutePattern.RawText ?? string.Empty)
        // MapStaticAssets attaches a StaticAssetDescriptor to every asset endpoint.
        || endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is not null
        || IsStaticAssetFallback(endpoint);

    // Outside a published app, MapStaticAssets also maps a development fallback. Per
    // https://github.com/dotnet/aspnetcore/blob/main/src/StaticAssets/src/Development/StaticAssetDevelopmentRuntimeHandler.cs
    // EnableSupport calls MapFallback("{**path:file}", ...), attaches HttpMethodMetadata(["GET", "HEAD"]), and adds no
    // authorization metadata. Only an endpoint with exactly that shape is allowed, so app code mapping the same pattern
    // without a policy is still reported.
    private static bool IsStaticAssetFallback(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText == StaticAssetFallbackPattern
        && endpoint.DisplayName == StaticAssetFallbackDisplayName
        && endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count == 0
        && endpoint.Metadata.GetMetadata<HttpMethodMetadata>() is { } methods
        && methods.HttpMethods.Order(StringComparer.Ordinal).SequenceEqual(["GET", "HEAD"]);

    private static (bool Parent, bool Device) Kinds(Endpoint endpoint)
    {
        var data = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
        var built = endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>();
        var policies = data.Select(item => item.Policy).OfType<string>().ToList();
        var schemes = data.Select(item => item.AuthenticationSchemes)
            .Concat(built.SelectMany(policy => policy.AuthenticationSchemes))
            .SelectMany(joined => (joined ?? string.Empty).Split(','))
            .Select(scheme => scheme.Trim())
            .ToList();
        var parent =
            policies.Contains(ParentPolicies.ParentToken)
            || policies.Contains(ParentPolicies.ParentAccount)
            || policies.Contains(ParentPolicies.VerifiedParent)
            || schemes.Contains(ParentPolicies.Scheme);
        var device = policies.Contains(DevicePolicies.DeviceToken) || schemes.Contains(DevicePolicies.Scheme);
        return (parent, device);
    }
}
