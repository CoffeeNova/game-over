using System.Runtime.InteropServices;
using GameOver.Windows.Application.Agents;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Agents;

internal sealed partial class WindowsExecutablePaths : IExecutablePaths
{
    private const string LongPathPrefix = @"\\?\";
    private const int Win32ErrorMask = 0xFFFF;

    public ResolvePathResult Resolve(string executable)
    {
        try
        {
            using var file = File.OpenHandle(executable, share: FileShare.ReadWrite | FileShare.Delete);
            return ReadFinalPath(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new PathUnresolvedError(exception.HResult & Win32ErrorMask);
        }
    }

    private static ResolvePathResult ReadFinalPath(SafeFileHandle file)
    {
        var buffer = new char[short.MaxValue];
        var length = GetFinalPathNameByHandle(file, buffer, buffer.Length, flags: 0);
        if (length == 0 || length >= buffer.Length)
            return new PathUnresolvedError(Marshal.GetLastPInvokeError());

        var path = new string(buffer, 0, length);
        return new ResolvedPath(
            path.StartsWith(LongPathPrefix, StringComparison.Ordinal) ? path[LongPathPrefix.Length..] : path
        );
    }

    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "GetFinalPathNameByHandleW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial int GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, int size, uint flags);
}
