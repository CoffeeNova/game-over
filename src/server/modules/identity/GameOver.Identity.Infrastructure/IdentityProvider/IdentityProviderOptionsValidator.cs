using GameOver.Identity.Application.IdentityProvider;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

internal sealed class IdentityProviderOptionsValidator : IValidateOptions<IdentityProviderOptions>
{
    private const string AllowInsecureHttpSetting =
        $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.AllowInsecureHttp)}";

    public ValidateOptionsResult Validate(string? name, IdentityProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [.. CheckAuthority(options), .. CheckRequiredSettings(options)];
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static List<string> CheckAuthority(IdentityProviderOptions options)
    {
        const string Setting = $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.Authority)}";
        if (options.Authority is not { IsAbsoluteUri: true } authority)
            return [$"{Setting} is required and must be an absolute URL."];

        List<string> failures = [];
        if (!IsSchemeAllowed(authority, options.AllowInsecureHttp))
            failures.Add($"{Setting} must use https unless {AllowInsecureHttpSetting} is true.");

        if (authority.Query.Length > 0 || authority.Fragment.Length > 0 || authority.UserInfo.Length > 0)
            failures.Add($"{Setting} must not contain a query, fragment, or user information.");

        return failures;
    }

    private static bool IsSchemeAllowed(Uri authority, bool allowInsecureHttp) =>
        authority.Scheme == Uri.UriSchemeHttps || (authority.Scheme == Uri.UriSchemeHttp && allowInsecureHttp);

    private static IEnumerable<string> CheckRequiredSettings(IdentityProviderOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Audience))
            yield return $"{IdentityProviderOptions.SectionName}:{nameof(options.Audience)} is required.";

        if (string.IsNullOrWhiteSpace(options.ParentClientId))
            yield return $"{IdentityProviderOptions.SectionName}:{nameof(options.ParentClientId)} is required.";

        if (options.BackchannelAddress is not { } backchannel)
            yield break;

        if (!options.AllowInsecureHttp)
            yield return BackchannelWithoutInsecureHttp();

        if (options.AllowInsecureHttp && !IsOrigin(backchannel))
            yield return BackchannelNotOrigin();
    }

    private static bool IsOrigin(Uri address) =>
        address.IsAbsoluteUri
        && address is { AbsolutePath: "/", Query: "", Fragment: "", UserInfo: "" }
        && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);

    private static string BackchannelWithoutInsecureHttp() =>
        $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.BackchannelAddress)} is allowed only "
        + $"when {AllowInsecureHttpSetting} is true.";

    private static string BackchannelNotOrigin() =>
        $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.BackchannelAddress)} must be an "
        + "absolute http or https URL without a path, query, fragment, or user information.";
}
