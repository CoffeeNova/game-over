using Microsoft.Extensions.Options;

namespace GameOver.Windows.Application.Sessions;

internal sealed class SessionOptionsValidator : IValidateOptions<SessionOptions>
{
    private static readonly TimeSpan _minimum = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _maximum = TimeSpan.FromMinutes(5);

    private const string Key = $"{SessionOptions.SectionName}:{nameof(SessionOptions.RefreshInterval)}";

    public ValidateOptionsResult Validate(string? name, SessionOptions options) =>
        options.RefreshInterval >= _minimum && options.RefreshInterval <= _maximum
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{Key} must be from {_minimum} to {_maximum}.");
}
