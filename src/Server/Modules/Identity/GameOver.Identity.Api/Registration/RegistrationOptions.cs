namespace GameOver.Identity.Api.Registration;

internal sealed class RegistrationOptions
{
    public const string SectionName = "Identity:Registration";

    // An accepted registration is not answered earlier than this, so response time does not reveal that an account
    // exists. Disabled by default until the right value is measured on the production hosting.
    public TimeSpan MinimumResponseTime { get; set; } = TimeSpan.Zero;
}
