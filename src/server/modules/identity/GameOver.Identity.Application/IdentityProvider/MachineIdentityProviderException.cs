namespace GameOver.Identity.Application.IdentityProvider;

// Thrown by IMachineIdentities when a provider call fails; the device identity handlers turn it into an expected error.
public sealed class MachineIdentityProviderException : Exception
{
    public MachineIdentityProviderException(string message)
        : base(message) { }

    public MachineIdentityProviderException(string message, Exception innerException)
        : base(message, innerException) { }
}
