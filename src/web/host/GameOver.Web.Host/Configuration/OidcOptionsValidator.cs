using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Configuration;

internal sealed class OidcOptionsValidator : IValidateOptions<OidcOptions>
{
    public ValidateOptionsResult Validate(string? name, OidcOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [.. CheckAuthority(options), .. CheckClient(options), .. CheckAudienceScope(options)];
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static IEnumerable<string> CheckAuthority(OidcOptions options)
    {
        if (!HttpAddress.TryParse(options.Authority, out var authority))
            yield return $"{Key(nameof(options.Authority))} is required and must be an absolute URL.";
        else if (!authority.IsHttps && !options.AllowInsecureHttp)
            yield return $"{Key(nameof(options.Authority))} must use https unless {Key(nameof(options.AllowInsecureHttp))} is true.";
    }

    private static IEnumerable<string> CheckClient(OidcOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId))
            yield return $"{Key(nameof(options.ClientId))} is required.";

        if (string.IsNullOrWhiteSpace(options.ClientSecret))
            yield return $"{Key(nameof(options.ClientSecret))} is required.";
    }

    private static IEnumerable<string> CheckAudienceScope(OidcOptions options)
    {
        if (string.IsNullOrEmpty(options.AudienceScope) || options.AudienceScope.Any(char.IsWhiteSpace))
            yield return $"{Key(nameof(options.AudienceScope))} is required and must be one scope without whitespace.";
    }

    private static string Key(string property) => $"{OidcOptions.SectionName}:{property}";
}
