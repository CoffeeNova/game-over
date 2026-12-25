using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Configuration;

internal sealed class PanelOptionsValidator : IValidateOptions<PanelOptions>
{
    private const string Failure =
        $"{PanelOptions.SectionName}:{nameof(PanelOptions.Origin)} is required and must be an https origin such as "
        + "https://panel.example, without a trailing slash; http is allowed only for a loopback host.";

    public ValidateOptionsResult Validate(string? name, PanelOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return IsOrigin(options.Origin) ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(Failure);
    }

    private static bool IsOrigin(string? value) =>
        HttpAddress.TryParse(value, out var origin)
        && value == origin.GetLeftPart(UriPartial.Authority)
        && origin.UserInfo.Length == 0
        && (origin.IsHttps || origin.IsLoopback);
}
