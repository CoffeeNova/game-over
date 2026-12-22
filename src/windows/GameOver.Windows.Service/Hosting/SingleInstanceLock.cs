namespace GameOver.Windows.Service.Hosting;

// A file opened without sharing, held for the life of the process. A global named mutex is not used: any user can
// create one while the service is stopped and block every later start.
internal sealed class SingleInstanceLock : IDisposable
{
    private readonly FileStream _stream;

    private const string FileName = "service.lock";
    private const int ErrorSharingViolation = unchecked((int)0x80070020);

    private SingleInstanceLock(FileStream stream) => _stream = stream;

    public static SingleInstanceLock Acquire(string dataRoot)
    {
        try
        {
            var path = Path.Combine(dataRoot, FileName);
            return new SingleInstanceLock(
                new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)
            );
        }
        catch (IOException exception) when (exception.HResult == ErrorSharingViolation)
        {
            throw new InvalidOperationException("Another GameOver service instance is running.", exception);
        }
    }

    public void Dispose() => _stream.Dispose();
}
