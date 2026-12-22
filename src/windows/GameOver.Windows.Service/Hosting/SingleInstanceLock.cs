using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.Service.Hosting;

// A file opened without sharing, held for the life of the process. A global named mutex is not used: any user can
// create one while the service is stopped and block every later start.
internal sealed class SingleInstanceLock : IDisposable
{
    private readonly IDisposable _file;

    private const string FileName = "service.lock";

    private SingleInstanceLock(IDisposable file) => _file = file;

    public static SingleInstanceLock Acquire(IFileSystem files, string dataRoot)
    {
        var file = files.OpenExclusively(Path.Combine(dataRoot, FileName));
        if (file is null)
            throw new InvalidOperationException("Another GameOver service instance is running.");

        return new SingleInstanceLock(file);
    }

    public void Dispose() => _file.Dispose();
}
