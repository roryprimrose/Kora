using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

using Kora.Core.Authorization.FileAccess;

using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.ScriptFileAccess;

public sealed partial class WindowsFileAccessBroker
{
    private sealed class Handle(SafeFileHandle handle, SafeFileHandle parent, FileAccessLocation final,
        FileAccessKind access, bool folder, bool created) : IFileAccessHandle
    {
        public FileAccessLocation FinalLocation => final;
        public FileAccessTargetKind TargetKind => isFolder ? FileAccessTargetKind.Folder : FileAccessTargetKind.File;
        public bool WasCreated => wasCreated;

        public async ValueTask<byte[]> ReadAsync(int maximumBytes, CancellationToken cancellationToken)
        {
            Require(FileAccessKind.Read, cancellationToken);
            if (isFolder || maximumBytes < 0) { throw new IOException("A bounded file read is required."); }
            var length = RandomAccess.GetLength(handle);
            if (length > maximumBytes) { throw new IOException("The file exceeds the script read limit."); }
            var bytes = new byte[checked((int)length)];
            var offset = 0;
            while (offset < bytes.Length)
            {
                var read = await RandomAccess.ReadAsync(handle, bytes.AsMemory(offset), offset, cancellationToken).ConfigureAwait(false);
                if (read == 0) { throw new IOException("The file changed during the bounded read."); }
                offset += read;
            }
            return bytes;
        }

        public async ValueTask WriteAsync(ReadOnlyMemory<byte> content, bool append, CancellationToken cancellationToken)
        {
            Require(FileAccessKind.Write, cancellationToken);
            if (isFolder) { throw new IOException("A folder cannot be written as file bytes."); }
            var offset = append ? RandomAccess.GetLength(handle) : 0;
            if (offset + content.Length > Kora.Core.Scripts.ScriptFileRequest.MaximumContentBytes)
            { throw new IOException("The write exceeds the script file limit."); }
            await RandomAccess.WriteAsync(handle, content, offset, cancellationToken).ConfigureAwait(false);
            if (!append) { RandomAccess.SetLength(handle, content.Length); }
            RandomAccess.FlushToDisk(handle);
        }

        public ValueTask<IReadOnlyList<(string Name, bool IsDirectory)>> ListAsync(CancellationToken cancellationToken)
        {
            Require(FileAccessKind.Read, cancellationToken);
            if (!isFolder) { throw new IOException("A folder handle is required for listing."); }
            var entries = new List<(string, bool)>();
            var buffer = Marshal.AllocHGlobal(65_536);
            try
            {
                var restart = true;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!GetFileInformationByHandleEx(handle, restart ? 15 : 14, buffer, 65_536))
                    {
                        var error = Marshal.GetLastPInvokeError();
                        if (error == 18) { break; }
                        throw new IOException("The issued folder could not be enumerated.", new Win32Exception(error));
                    }
                    restart = false;
                    var offset = 0;
                    while (true)
                    {
                        if (offset < 0 || offset > 65_536 - 68) { throw new IOException("Invalid native directory record."); }
                        var item = buffer + offset;
                        var next = Marshal.ReadInt32(item);
                        var attributes = Marshal.ReadInt32(item, 56);
                        var bytes = Marshal.ReadInt32(item, 60);
                        if (bytes <= 0 || bytes % 2 != 0 || bytes > 65_536 - offset - 68)
                        { throw new IOException("Invalid native directory name."); }
                        var name = Marshal.PtrToStringUni(item + 68, bytes / 2)!;
                        if (name is not ("." or ".."))
                        {
                            if (entries.Count == 1024) { throw new IOException("The folder exceeds the script listing limit."); }
                            entries.Add((name, (attributes & 0x10) != 0));
                        }
                        if (next == 0) { break; }
                        if (next < 68) { throw new IOException("Invalid native directory record length."); }
                        offset += next;
                    }
                }
                return ValueTask.FromResult<IReadOnlyList<(string Name, bool IsDirectory)>>(entries);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public ValueTask DeleteAsync(CancellationToken cancellationToken)
        {
            Require(FileAccessKind.Delete, cancellationToken);
            var disposition = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                Marshal.WriteInt32(disposition, 1);
                if (!SetFileInformationByHandle(handle, 4, disposition, sizeof(int)))
                { throw new IOException("The issued target could not be deleted.", new Win32Exception(Marshal.GetLastPInvokeError())); }
                return ValueTask.CompletedTask;
            }
            finally { Marshal.FreeHGlobal(disposition); }
        }

        public ValueTask MoveAsync(IFileAccessHandle destination, bool replace, CancellationToken cancellationToken)
        {
            Require(FileAccessKind.Write, cancellationToken);
            if (destination is not Handle target || target.accessKind != FileAccessKind.Write
                || target.isFolder != isFolder || target.FinalLocation.Volume != final.Volume
                || (!replace && !target.wasCreated))
            { throw new IOException("The rename requires a compatible issued destination on the same volume."); }
            target.Require(FileAccessKind.Write, cancellationToken);
            if (isFolder && !target.wasCreated)
            { throw new IOException("A folder rename requires a new exact destination, not an existing folder."); }
            if (isFolder)
            {
                var disposition = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    Marshal.WriteInt32(disposition, 1);
                    if (!SetFileInformationByHandle(target.NativeHandle, 4, disposition, sizeof(int)))
                    { throw new IOException("The temporary destination folder could not be released.", new Win32Exception(Marshal.GetLastPInvokeError())); }
                    target.NativeHandle.Dispose();
                }
                finally { Marshal.FreeHGlobal(disposition); }
            }
            var name = Encoding.Unicode.GetBytes(target.FinalLocation.Path.Components[^1]);
            var rootOffset = IntPtr.Size == 8 ? 8 : 4;
            var lengthOffset = rootOffset + IntPtr.Size;
            var nameOffset = lengthOffset + sizeof(int);
            var data = Marshal.AllocHGlobal(nameOffset + name.Length + sizeof(char));
            try
            {
                Marshal.Copy(new byte[nameOffset], 0, data, nameOffset);
                // POSIX replacement retains other opened handles to the old destination rather than reopening it.
                Marshal.WriteInt32(data, 3);
                Marshal.WriteIntPtr(data, rootOffset, target.parentHandle.DangerousGetHandle());
                Marshal.WriteInt32(data, lengthOffset, name.Length);
                Marshal.Copy(name, 0, data + nameOffset, name.Length);
                Marshal.WriteInt16(data, nameOffset + name.Length, 0);
                var status = NtSetInformationFile(handle, out _, data, checked((uint)(nameOffset + name.Length)), 65);
                if (status < 0)
                { throw new IOException("The issued target could not be renamed.", new Win32Exception(checked((int)RtlNtStatusToDosError(status)))); }
                return ValueTask.CompletedTask;
            }
            finally { Marshal.FreeHGlobal(data); }
        }

        private readonly FileAccessKind accessKind = access;
        private readonly bool isFolder = folder;
        private readonly bool wasCreated = created;
        private readonly SafeFileHandle parentHandle = parent;
        private SafeFileHandle NativeHandle => handle;

        private void Require(FileAccessKind required, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(handle.IsClosed, this);
            if (accessKind != required) { throw new UnauthorizedAccessException("The issued handle does not admit this operation."); }
        }

        public void Dispose()
        {
            handle.Dispose();
            parentHandle.Dispose();
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int informationClass, nint information, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass, nint information, uint size);

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock { internal nint Status; internal nuint Information; }

    [LibraryImport("ntdll.dll")]
    private static partial int NtSetInformationFile(SafeFileHandle handle, out IoStatusBlock status, nint information, uint size, int informationClass);

    [LibraryImport("ntdll.dll")]
    private static partial uint RtlNtStatusToDosError(int status);
}
