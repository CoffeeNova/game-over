using GameOver.Identity.Application.Verification;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Api.Verification;

internal sealed class EmailVerificationOptionsValidator : IValidateOptions<EmailVerificationOptions>
{
    private const string Variable = "Identity__EmailVerification__";

    private readonly IHostEnvironment _environment;

    public EmailVerificationOptionsValidator(IHostEnvironment environment)
    {
        _environment = environment;
    }

    public ValidateOptionsResult Validate(string? name, EmailVerificationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [.. CheckBaseUrl(options.PublicBaseUrl), .. CheckCaps(options)];
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private List<string> CheckBaseUrl(Uri? url)
    {
        const string Setting = Variable + nameof(EmailVerificationOptions.PublicBaseUrl);
        if (url is not { IsAbsoluteUri: true })
            return [$"Environment variable {Setting} is required and must be an absolute URL."];

        List<string> failures = [];
        if (!IsSchemeAllowed(url))
            failures.Add($"Environment variable {Setting} must use https outside Development and Testing.");

        if (url.Query.Length > 0 || url.Fragment.Length > 0)
            failures.Add($"Environment variable {Setting} must not contain a query or a fragment.");

        if (url.AbsolutePath != "/")
        {
            failures.Add(
                $"Environment variable {Setting} must be an origin (scheme, host, optional port) without a path."
            );
        }

        if (url.UserInfo.Length > 0)
            failures.Add($"Environment variable {Setting} must not contain user information.");

        return failures;
    }

    private bool IsSchemeAllowed(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps
        || (url.Scheme == Uri.UriSchemeHttp && (_environment.IsDevelopment() || _environment.IsEnvironment("Testing")));

    private static IEnumerable<string> CheckCaps(EmailVerificationOptions options)
    {
        if (options.PerAccountCap < 0)
            yield return $"Environment variable {Variable}{nameof(options.PerAccountCap)} must not be negative.";

        if (options.PerAccountWindow <= TimeSpan.Zero)
            yield return $"Environment variable {Variable}{nameof(options.PerAccountWindow)} must be positive.";

        if (options.GlobalHourlyCap < 0)
            yield return $"Environment variable {Variable}{nameof(options.GlobalHourlyCap)} must not be negative.";

        if (options.GlobalDailyCap < 0)
            yield return $"Environment variable {Variable}{nameof(options.GlobalDailyCap)} must not be negative.";
    }
}
