namespace GameOver.Windows.Application.Credentials;

// ADR-0030, decision 5.
internal sealed class CredentialProtection : ICredentialProtection
{
    private readonly IUserDataProtection _data;
    private readonly IThreadIdentity _identity;

    public CredentialProtection(IUserDataProtection data, IThreadIdentity identity)
    {
        _data = data;
        _identity = identity;
    }

    public byte[] Protect(byte[] secret)
    {
        RequireNoImpersonation();
        return _data.Protect(secret);
    }

    public UnprotectResult Unprotect(byte[] blob)
    {
        RequireNoImpersonation();
        return _data.Unprotect(blob);
    }

    // While a thread impersonates, the blob would be bound to the impersonated user.
    private void RequireNoImpersonation()
    {
        if (_identity.IsImpersonating)
            throw new InvalidOperationException("Credentials cannot be protected while impersonating.");
    }
}
