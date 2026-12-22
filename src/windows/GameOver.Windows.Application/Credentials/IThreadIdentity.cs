namespace GameOver.Windows.Application.Credentials;

public interface IThreadIdentity
{
    bool IsImpersonating { get; }
}
