using System.ComponentModel.DataAnnotations;

namespace GameOver.Notifications.Infrastructure.Email;

internal sealed class SmtpOptions
{
    public const string SectionName = "Notifications:Smtp";

    [Required(ErrorMessage = "Environment variable Notifications__Smtp__Host is required.")]
    public required string Host { get; init; }

    [Range(1, 65535, ErrorMessage = "Environment variable Notifications__Smtp__Port must be between 1 and 65535.")]
    public int Port { get; init; } = 1025;

    [EnumDataType(
        typeof(SmtpSecurity),
        ErrorMessage = "Environment variable Notifications__Smtp__Security must be None, StartTls, or SslOnConnect."
    )]
    public SmtpSecurity Security { get; init; } = SmtpSecurity.StartTls;

    public string UserName { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    [Required(ErrorMessage = "Environment variable Notifications__Smtp__SenderAddress is required.")]
    [EmailAddress(ErrorMessage = "Environment variable Notifications__Smtp__SenderAddress must be an email address.")]
    public required string SenderAddress { get; init; }

    public string SenderName { get; init; } = "Game Over";

    [Range(
        typeof(TimeSpan),
        "00:00:01",
        "00:10:00",
        ErrorMessage = "Environment variable Notifications__Smtp__Timeout must be between 00:00:01 and 00:10:00."
    )]
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
}
