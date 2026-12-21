using System.Security.AccessControl;
using GameOver.Windows.Infrastructure.Storage.Native;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Storage;

// One open entry of the data root. Facts and changes go through the handle, never through the path again.
internal sealed class EntryHandle : IDisposable
{
    private readonly SafeFileHandle _handle;

    private EntryHandle(string path, SafeFileHandle handle)
    {
        Path = path;
        _handle = handle;
    }

    public string Path { get; }

    public static EntryHandle? TryOpen(string path, uint access)
    {
        var handle = FileHandles.TryOpen(path, access);
        return handle is null ? null : new EntryHandle(path, handle);
    }

    public (bool IsDirectory, bool IsReparsePoint) Kind() => FileHandles.ReadKind(_handle);

    public uint LinkCount() => FileHandles.ReadLinkCount(_handle);

    public RawSecurityDescriptor Security() =>
        FileHandles.ReadSecurity(_handle, FileHandles.OwnerInformation | FileHandles.DaclInformation);

    public void SetSecurity(uint information, byte[] descriptor) =>
        FileHandles.WriteSecurity(_handle, information, descriptor);

    public List<string> ChildPaths() =>
        [.. FileHandles.ListNames(_handle).Select(name => System.IO.Path.Combine(Path, name))];

    public void Delete() => FileHandles.MarkForDeletion(_handle);

    public void RenameTo(string newPath) => FileHandles.Rename(_handle, newPath);

    public void Dispose() => _handle.Dispose();
}
