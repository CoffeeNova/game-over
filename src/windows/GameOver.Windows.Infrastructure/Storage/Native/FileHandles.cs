using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Storage.Native;

// Constants and layouts come from the Windows SDK headers and Microsoft Learn (FILE_INFO_BY_HANDLE_CLASS,
// FILE_FULL_DIR_INFO, FILE_STANDARD_INFO, FILE_ATTRIBUTE_TAG_INFO, FILE_ID_INFO, FILE_RENAME_INFO).
internal static partial class FileHandles
{
    public const uint ListDirectory = 0x1;
    public const uint ReadAttributesAccess = 0x80;
    public const uint DeleteAccess = 0x10000;
    public const uint ReadControl = 0x20000;
    public const uint WriteDac = 0x40000;
    public const uint WriteOwner = 0x80000;

    public const uint OwnerInformation = 0x1;
    public const uint DaclInformation = 0x4;
    public const uint ProtectedDaclInformation = 0x80000000;
    public const uint UnprotectedDaclInformation = 0x20000000;

    private const uint ShareReadWrite = 0x3;
    private const uint OpenExisting = 3;
    private const uint BackupSemanticsAndOpenReparsePoint = 0x02000000 | 0x00200000;

    // https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation: this prefix lifts the
    // MAX_PATH (260) limit on its own, unlike the per-PC LongPathsEnabled setting, which also needs an application
    // manifest declaring longPathAware.
    private const string ExtendedLengthPrefix = @"\\?\";

    private const int FileStandardInfo = 1;
    private const int FileRenameInfo = 3;
    private const int FileAttributeTagInfo = 9;
    private const int FileFullDirectoryInfo = 14;
    private const int FileFullDirectoryRestartInfo = 15;
    private const int FileDispositionInfoEx = 21;

    // DELETE | POSIX_SEMANTICS | IGNORE_READONLY_ATTRIBUTE
    private const uint DispositionDeleteNow = 0x1 | 0x2 | 0x10;

    private const uint DirectoryAttribute = 0x10;
    private const uint ReparsePointAttribute = 0x400;

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorNoMoreFiles = 18;
    private const int ErrorAccessDenied = 5;

    private const int DirectoryEntryNameOffset = 68;
    private const int DirectoryEntryNameLengthOffset = 60;
    private const int RenameInfoNameLengthOffset = 16;
    private const int RenameInfoNameOffset = 20;

    // Never follows a link: every entry is opened as the entry itself and without sharing delete, so it stays pinned.
    public static SafeFileHandle? TryOpen(string path, uint access)
    {
        var handle = CreateFile(
            WithExtendedLengthPrefix(path),
            access,
            ShareReadWrite,
            0,
            OpenExisting,
            BackupSemanticsAndOpenReparsePoint,
            0
        );
        if (!handle.IsInvalid)
            return handle;

        var error = Marshal.GetLastPInvokeError();
        return error is ErrorFileNotFound or ErrorPathNotFound ? null : throw new Win32Exception(error);
    }

    public static bool IsAccessDenied(Win32Exception exception) => exception.NativeErrorCode == ErrorAccessDenied;

    public static (bool IsDirectory, bool IsReparsePoint) ReadKind(SafeFileHandle handle)
    {
        Span<byte> buffer = stackalloc byte[8];
        Query(handle, FileAttributeTagInfo, buffer);
        var attributes = BitConverter.ToUInt32(buffer);
        return ((attributes & DirectoryAttribute) != 0, (attributes & ReparsePointAttribute) != 0);
    }

    public static uint ReadLinkCount(SafeFileHandle handle)
    {
        Span<byte> buffer = stackalloc byte[24];
        Query(handle, FileStandardInfo, buffer);
        return BitConverter.ToUInt32(buffer[16..]);
    }

    public static RawSecurityDescriptor ReadSecurity(SafeFileHandle handle, uint information)
    {
        var buffer = new byte[512];
        while (!GetKernelObjectSecurity(handle, information, buffer, (uint)buffer.Length, out var needed))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != ErrorInsufficientBuffer)
                throw new Win32Exception(error);

            buffer = new byte[needed];
        }

        return new RawSecurityDescriptor(buffer, 0);
    }

    public static void WriteSecurity(SafeFileHandle handle, uint information, byte[] descriptor)
    {
        if (!SetKernelObjectSecurity(handle, information, descriptor))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public static List<string> ListNames(SafeFileHandle directory)
    {
        List<string> names = [];
        var buffer = new byte[64 * 1024];
        var infoClass = FileFullDirectoryRestartInfo;
        while (TryFillDirectoryBuffer(directory, infoClass, buffer))
        {
            infoClass = FileFullDirectoryInfo;
            CollectNames(buffer, names);
        }

        return names;
    }

    public static void MarkForDeletion(SafeFileHandle handle)
    {
        Span<byte> flags = stackalloc byte[4];
        BitConverter.TryWriteBytes(flags, DispositionDeleteNow);
        if (!SetFileInformationByHandle(handle, FileDispositionInfoEx, flags, 4))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public static void Rename(SafeFileHandle handle, string newPath)
    {
        var name = Encoding.Unicode.GetBytes(WithExtendedLengthPrefix(newPath));
        var buffer = new byte[RenameInfoNameOffset + name.Length + 2];
        BitConverter.TryWriteBytes(buffer.AsSpan(RenameInfoNameLengthOffset), name.Length);
        name.CopyTo(buffer, RenameInfoNameOffset);
        if (!SetFileInformationByHandle(handle, FileRenameInfo, buffer, (uint)buffer.Length))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private static string WithExtendedLengthPrefix(string path) =>
        path.StartsWith(ExtendedLengthPrefix, StringComparison.Ordinal) ? path : ExtendedLengthPrefix + path;

    private static void Query(SafeFileHandle handle, int infoClass, Span<byte> buffer)
    {
        if (!GetFileInformationByHandleEx(handle, infoClass, buffer, (uint)buffer.Length))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private static bool TryFillDirectoryBuffer(SafeFileHandle directory, int infoClass, byte[] buffer)
    {
        if (GetFileInformationByHandleEx(directory, infoClass, buffer, (uint)buffer.Length))
            return true;

        var error = Marshal.GetLastPInvokeError();
        return error == ErrorNoMoreFiles ? false : throw new Win32Exception(error);
    }

    private static void CollectNames(byte[] buffer, List<string> names)
    {
        var offset = 0;
        uint next;
        do
        {
            next = BitConverter.ToUInt32(buffer, offset);
            var length = (int)BitConverter.ToUInt32(buffer, offset + DirectoryEntryNameLengthOffset);
            var name = Encoding.Unicode.GetString(buffer, offset + DirectoryEntryNameOffset, length);
            if (name is not ("." or ".."))
                names.Add(name);

            offset += (int)next;
        } while (next != 0);
    }

    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "CreateFileW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial SafeFileHandle CreateFile(
        string fileName,
        uint access,
        uint share,
        nint security,
        uint disposition,
        uint flags,
        nint template
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(
        SafeFileHandle file,
        int infoClass,
        Span<byte> info,
        uint size
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(
        SafeFileHandle file,
        int infoClass,
        ReadOnlySpan<byte> info,
        uint size
    );

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKernelObjectSecurity(
        SafeFileHandle handle,
        uint information,
        Span<byte> descriptor,
        uint length,
        out uint lengthNeeded
    );

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKernelObjectSecurity(
        SafeFileHandle handle,
        uint information,
        ReadOnlySpan<byte> descriptor
    );
}
