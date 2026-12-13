using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;

namespace GameOver.Host.IntegrationTests.Authorization;

internal static class EndpointAuthorization
{
    private const string StaticAssetFallbackPattern = "{**path:file}";

    private static readonly HashSet<string> _anonymousEndpoints = ["/health/live", "/health/ready"];

    public static IReadOnlyList<string> Violations(IEnumerable<Endpoint> endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        return [.. endpoints.OfType<RouteEndpoint>().Select(Violation).OfType<string>()];
    }

    private static string? Violation(RouteEndpoint endpoint)
    {
        if (IsAllowedAnonymous(endpoint))
            return null;

        var (parent, device) = Kinds(endpoint);
        if (parent && device)
            return $"{endpoint.DisplayName}: parent and device";

        return parent || device ? null : $"{endpoint.DisplayName}: no policy";
    }

    private static bool IsAllowedAnonymous(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
        || _anonymousEndpoints.Contains(endpoint.RoutePattern.RawText ?? string.Empty)
        // MapStaticAssets attaches a StaticAssetDescriptor to every asset endpoint.
        || endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is not null
        || IsStaticAssetFallback(endpoint);

    // Outside a published app, MapStaticAssets also maps a fallback that serves assets added after startup:
    // MapFallback("{**path:file}") in StaticAssetDevelopmentRuntimeHandler. Only that exact pattern is allowed.
    private static bool IsStaticAssetFallback(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText == StaticAssetFallbackPattern;

    private static (bool Parent, bool Device) Kinds(Endpoint endpoint)
    {
        var policies = endpoint
            .Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Select(data => data.Policy)
            .OfType<string>()
            .ToList();
        var schemes = endpoint
            .Metadata.GetOrderedMetadata<IAuthorizeData>()
            .SelectMany(data => (data.AuthenticationSchemes ?? string.Empty).Split(','))
            .Select(scheme => scheme.Trim())
            .ToList();
        var parent =
            policies.Contains(ParentPolicies.ParentToken)
            || policies.Contains(ParentPolicies.ParentAccount)
            || schemes.Contains(ParentPolicies.Scheme);
        var device = policies.Contains(DevicePolicies.DeviceToken) || schemes.Contains(DevicePolicies.Scheme);
        return (parent, device);
    }
}
