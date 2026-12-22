namespace GameOver.Windows.Application.Credentials;

/// <summary>Encrypts data so that only the account of the calling thread can decrypt it, on this PC.</summary>
public interface IUserDataProtection
{
    byte[] Protect(byte[] secret);

    UnprotectResult Unprotect(byte[] blob);
}
