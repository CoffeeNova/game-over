namespace GameOver.Windows.Service.Hosting;

internal interface ISingleInstanceLock : IDisposable;

// A file opened without sharing, held for the life of the process. A global named mutex is not used: any user can
// create one while the service is stopped and block every later start.
internal sealed class SingleInstanceLock : ISingleInstanceLock
{
    private const string FileName = "service.lock";

    private readonly FileStream _stream;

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
        catch (IOException exception)
        {
            throw new InvalidOperationException("Another GameOver service instance is running.", exception);
        }
    }

    public void Dispose() => _stream.Dispose();
}
