using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Configuration;

internal sealed class ApiOptionsValidator : IValidateOptions<ApiOptions>
{
    private const string BaseAddressKey = $"{ApiOptions.SectionName}:{nameof(ApiOptions.BaseAddress)}";
    private const string AllowInsecureHttpKey = $"{ApiOptions.SectionName}:{nameof(ApiOptions.AllowInsecureHttp)}";

    public ValidateOptionsResult Validate(string? name, ApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!HttpAddress.TryParse(options.BaseAddress, out var address) || !address.IsOriginOnly)
            return ValidateOptionsResult.Fail($"{BaseAddressKey} is required and must be a URL without a path.");

        return address.IsHttps || options.AllowInsecureHttp
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{BaseAddressKey} must use https unless {AllowInsecureHttpKey} is true.");
    }
}
