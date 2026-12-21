using System.Security.Cryptography;
using System.Security.Principal;
using GameOver.Windows.Application.Credentials;

namespace GameOver.Windows.Infrastructure.Credentials;

// User scope under the LocalSystem account: a process of another account cannot decrypt the blob even with a copy.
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
            // An unreadable blob means the device is not paired; the caller decides what to do.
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
