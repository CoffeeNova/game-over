using System.Security.Cryptography;
using System.Security.Principal;
using GameOver.Windows.Application.Credentials;

namespace GameOver.Windows.Infrastructure.Credentials;

// ADR-0030, decision 5.
internal sealed class DpapiCredentialProtection : ICredentialProtection
{
    public byte[] Protect(byte[] secret)
    {
        RequireNoImpersonation();
        return ProtectedData.Protect(secret, null, DataProtectionScope.CurrentUser);
    }

    public UnprotectResult Unprotect(byte[] blob)
    {
        RequireNoImpersonation();
        try
        {
            return ProtectedData.Unprotect(blob, null, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            // Tampered, truncated, or bound to another account.
            return new CredentialUnreadableError();
        }
    }

    // While a thread impersonates, user scope would bind the blob to the impersonated user.
    private static void RequireNoImpersonation()
    {
        if (WindowsIdentity.GetCurrent(ifImpersonating: true) is not null)
            throw new InvalidOperationException("Credentials cannot be protected while impersonating.");
    }
}
