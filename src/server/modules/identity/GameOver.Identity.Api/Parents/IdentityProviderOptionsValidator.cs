using GameOver.Identity.Application.Parents;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Api.Parents;

internal sealed class IdentityProviderOptionsValidator : IValidateOptions<IdentityProviderOptions>
{
    private const string TestingEnvironment = "Testing";

    private readonly IHostEnvironment _environment;

    public IdentityProviderOptionsValidator(IHostEnvironment environment)
    {
        _environment = environment;
    }

    public ValidateOptionsResult Validate(string? name, IdentityProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [.. CheckAuthority(options.Authority), .. CheckRequiredSettings(options)];
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private List<string> CheckAuthority(Uri? authority)
    {
        const string Setting = $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.Authority)}";
        if (authority is not { IsAbsoluteUri: true })
            return [$"{Setting} is required and must be an absolute URL."];

        List<string> failures = [];
        if (!IsSchemeAllowed(authority))
            failures.Add($"{Setting} must use https outside Development and Testing.");

        if (authority.Query.Length > 0 || authority.Fragment.Length > 0 || authority.UserInfo.Length > 0)
            failures.Add($"{Setting} must not contain a query, fragment, or user information.");

        return failures;
    }

    private bool IsSchemeAllowed(Uri authority) =>
        authority.Scheme == Uri.UriSchemeHttps || (authority.Scheme == Uri.UriSchemeHttp && IsLocalEnvironment);

    private IEnumerable<string> CheckRequiredSettings(IdentityProviderOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Audience))
            yield return $"{IdentityProviderOptions.SectionName}:{nameof(options.Audience)} is required.";

        if (string.IsNullOrWhiteSpace(options.ParentClientId))
            yield return $"{IdentityProviderOptions.SectionName}:{nameof(options.ParentClientId)} is required.";

        if (options.BackchannelAddress is not { } backchannel)
            yield break;

        if (!IsLocalEnvironment)
            yield return BackchannelOutsideLocal();

        if (IsLocalEnvironment && !IsOrigin(backchannel))
            yield return BackchannelNotOrigin();
    }

    private bool IsLocalEnvironment => _environment.IsDevelopment() || _environment.IsEnvironment(TestingEnvironment);

    private static bool IsOrigin(Uri address) =>
        address.IsAbsoluteUri
        && address is { AbsolutePath: "/", Query: "", Fragment: "", UserInfo: "" }
        && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);

    private static string BackchannelOutsideLocal() =>
        $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.BackchannelAddress)} is allowed only "
        + "in Development and Testing.";

    private static string BackchannelNotOrigin() =>
        $"{IdentityProviderOptions.SectionName}:{nameof(IdentityProviderOptions.BackchannelAddress)} must be an "
        + "absolute http or https URL without a path, query, fragment, or user information.";
}
