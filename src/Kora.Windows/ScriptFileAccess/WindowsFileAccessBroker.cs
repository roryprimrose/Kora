using System.ComponentModel;
using System.Runtime.InteropServices;

using Kora.Core.Authorization.FileAccess;
using Kora.Core.Dependencies;

using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.ScriptFileAccess;

/// <summary>
/// Resolves untrusted paths through the final path of handles the host opens itself and opens targets with
/// exactly the requested access. Locations bind to the volume GUID, so drive-letter changes neither move nor
/// transfer a rule. Network, device and stream paths are refused before any open.
/// </summary>
public sealed partial class WindowsFileAccessBroker(IApplicationDataPaths paths) : IFileAccessBroker
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint Delete = 0x00010000;
    private const uint ReadAttributes = 0x80;
    // FILE_LIST_DIRECTORY | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES | SYNCHRONIZE
    private const uint FolderWrite = 0x100187;
    private const uint ShareReadWrite = 0x3;
    private const uint ShareAll = 0x7;
    private const uint CreateNew = 1;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint DirectoryAttribute = 0x10;
    private const uint VolumeNameDos = 0x0;
    private const uint VolumeNameGuid = 0x1;
    private const int MaximumPath = 32_768;

    public ValueTask<FileAccessResolution> ResolveAsync(string path, FileAccessTargetKind kind, FileAccessKind access,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(access) || !FileAccessPath.TryParse(path, out var parsed))
        { return ValueTask.FromResult(FileAccessResolution.Failed(FileAccessResolutionStatus.InvalidPath)); }
        if (!IsLocalDrive(parsed)) { return ValueTask.FromResult(FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported)); }
        return ValueTask.FromResult(Resolve(parsed, kind, access));
    }

    public ValueTask<FileAccessLocation?> NearestExistingFolderAsync(FileAccessLocation location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        for (var candidate = location; candidate is not null; candidate = candidate.Parent)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var handle = Open(VolumePath(candidate), ReadAttributes, ShareAll, OpenExisting, BackupSemantics);
            if (!handle.IsInvalid && IsDirectory(handle) && TryFinal(handle, out var final))
            { return ValueTask.FromResult<FileAccessLocation?>(final); }
        }
        return ValueTask.FromResult<FileAccessLocation?>(null);
    }

    public ValueTask<IFileAccessHandle> OpenAsync(FileAccessLocation target, FileAccessTargetKind kind, FileAccessKind access,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        var folder = kind == FileAccessTargetKind.Folder;
        var rights = access switch
        {
            FileAccessKind.Read => GenericRead,
            FileAccessKind.Write => folder ? FolderWrite | Delete : GenericRead | GenericWrite | Delete,
            _ => Delete | ReadAttributes,
        };
        var sharing = ShareAll;
        var flags = folder ? BackupSemantics : 0;
        var handle = Open(VolumePath(target), rights, sharing, OpenExisting, flags);
        var created = false;
        if (handle.IsInvalid && access == FileAccessKind.Write && Marshal.GetLastPInvokeError() is 2)
        {
            handle.Dispose();
            handle = Create(target, folder, rights, sharing);
            created = true;
        }
        try
        {
            if (handle.IsInvalid)
            { throw new IOException("The file-access target could not be opened.", new Win32Exception(Marshal.GetLastPInvokeError())); }
            if (IsDirectory(handle) != folder) { throw new IOException("The opened file-access target changed kind."); }
            if (!folder && HasMultipleLinks(handle))
            { throw new IOException("Files with multiple hard links are not supported by the script broker."); }
            if (!TryFinal(handle, out var final)) { throw new IOException("The opened file-access target has no local final path."); }
            var parent = final.Parent ?? final;
            var pinned = Open(VolumePath(parent), access == FileAccessKind.Write ? FolderWrite : ReadAttributes,
                ShareReadWrite, OpenExisting, BackupSemantics);
            if (pinned.IsInvalid || !TryFinal(pinned, out var finalParent) || !finalParent.IsSame(parent))
            {
                pinned.Dispose();
                throw new IOException("The file-access parent changed before handle release.");
            }
            return ValueTask.FromResult<IFileAccessHandle>(new Handle(handle, pinned, final, access, folder, created));
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public FileAccessLocations ReadLocations()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var users = Path.GetDirectoryName(profile.TrimEnd('\\'));
        // Kora's own install and private data must resolve; failing to establish them refuses all file access.
        var required = new[] { AppContext.BaseDirectory, paths.LocalRoot, paths.RoamingRoot }.Select(RequireFolder);
        var credentials = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Credentials"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Credentials"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Protect"),
        }.Select(OptionalFolder).OfType<FileAccessLocation>();
        var subtrees = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        }.Concat(OtherProfiles(users, profile)).Select(OptionalFolder).OfType<FileAccessLocation>();
        var containers = new[] { profile, users }.Select(OptionalFolder).OfType<FileAccessLocation>();
        return new([.. required, .. credentials], containers, subtrees);
    }

    private static IEnumerable<string> OtherProfiles(string? users, string profile) =>
        users is null || !Directory.Exists(users) ? []
            : Directory.EnumerateDirectories(users).Where(directory =>
                !string.Equals(directory.TrimEnd('\\'), profile.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

    private FileAccessLocation RequireFolder(string path) =>
        OptionalFolder(path) ?? throw new InvalidDataException("A protected Kora location could not be established.");

    private static FileAccessLocation? OptionalFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !FileAccessPath.TryParse(path, out var parsed) || !IsLocalDrive(parsed)) { return null; }
        var resolved = Resolve(parsed, FileAccessTargetKind.Folder, FileAccessKind.Read);
        return resolved.Exists ? resolved.Location : null;
    }

    private static FileAccessResolution Resolve(FileAccessPath path, FileAccessTargetKind kind, FileAccessKind access)
    {
        using (var handle = Open(@"\\?\" + path.Value, ReadAttributes, ShareAll, OpenExisting, BackupSemantics))
        {
            if (!handle.IsInvalid)
            {
                if (IsDirectory(handle) != (kind == FileAccessTargetKind.Folder))
                { return FileAccessResolution.Failed(FileAccessResolutionStatus.KindMismatch); }
                return TryFinal(handle, out var final)
                    ? new(FileAccessResolutionStatus.Resolved, final, Exists: true)
                    : FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported);
            }
            if (Marshal.GetLastPInvokeError() is not (2 or 3) || access != FileAccessKind.Write || path.IsDriveRoot)
            { return FileAccessResolution.Failed(FileAccessResolutionStatus.NotFound); }
        }
        // A write target may not exist yet: resolve the nearest existing ancestor, then append the validated names.
        var missing = new Stack<string>();
        missing.Push(path.Components[^1]);
        for (var parent = path.Parent; parent is not null; parent = parent.Parent)
        {
            using var ancestor = Open(@"\\?\" + parent.Value, ReadAttributes, ShareAll, OpenExisting, BackupSemantics);
            if (ancestor.IsInvalid)
            {
                if (parent.IsDriveRoot || Marshal.GetLastPInvokeError() is not (2 or 3)) { break; }
                missing.Push(parent.Components[^1]);
                continue;
            }
            if (!IsDirectory(ancestor) || !TryFinal(ancestor, out var final))
            { return FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported); }
            while (missing.TryPop(out var component)) { final = final.Append(component); }
            return new(FileAccessResolutionStatus.Resolved, final, Exists: false);
        }
        return FileAccessResolution.Failed(FileAccessResolutionStatus.NotFound);
    }

    // Creation happens only under a pinned parent whose own final location is verified, so a swapped
    // intermediate junction cannot redirect the new item outside the evaluated location.
    private static SafeFileHandle Create(FileAccessLocation target, bool folder, uint rights, uint sharing)
    {
        var parent = target.Parent ?? throw new IOException("A drive root cannot be created.");
        using var pinned = Open(VolumePath(parent), ReadAttributes, ShareReadWrite, OpenExisting, BackupSemantics);
        if (pinned.IsInvalid || !IsDirectory(pinned) || !TryFinal(pinned, out var finalParent) || !finalParent.IsSame(parent))
        { throw new IOException("The parent of the new file-access target changed or is unavailable."); }
        var path = VolumePath(target);
        if (!folder) { return Open(path, rights, sharing, CreateNew, 0); }
        if (!CreateDirectory(path, nint.Zero))
        { throw new IOException("The folder could not be created.", new Win32Exception(Marshal.GetLastPInvokeError())); }
        return Open(path, rights, sharing, OpenExisting, BackupSemantics);
    }

    private static bool IsLocalDrive(FileAccessPath path) => GetDriveType(path.Drive + @":\") is 2 or 3 or 5 or 6;

    private static string VolumePath(FileAccessLocation location) =>
        @"\\?\Volume{" + location.Volume.ToString("D") + @"}\" + string.Join('\\', location.Path.Components);

    private static SafeFileHandle Open(string path, uint rights, uint sharing, uint disposition, uint flags) =>
        CreateFile(path, rights, sharing, nint.Zero, disposition, flags, nint.Zero);

    private static unsafe bool IsDirectory(SafeFileHandle handle)
    {
        HandleInfo info;
        return GetFileInformationByHandle(handle, &info) ? (info.Attributes & DirectoryAttribute) != 0
            : throw new IOException("Native file metadata could not be read.");
    }

    private static unsafe bool HasMultipleLinks(SafeFileHandle handle)
    {
        HandleInfo info;
        return GetFileInformationByHandle(handle, &info) ? info.Links != 1
            : throw new IOException("Native file identity could not be read.");
    }

    private static bool TryFinal(SafeFileHandle handle, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FileAccessLocation? location)
    {
        location = null;
        var dos = FinalPath(handle, VolumeNameDos);
        var guid = FinalPath(handle, VolumeNameGuid);
        if (dos is null || guid is null || !dos.StartsWith(@"\\?\", StringComparison.Ordinal)
            || dos.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
            || !guid.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase) || guid.Length < 49 || guid[47] != '}'
            || !Guid.TryParseExact(guid[11..47], "D", out var volume) || volume == Guid.Empty
            || !FileAccessPath.TryParse(dos[4..], out var path))
        { return false; }
        location = new(volume, path);
        return true;
    }

    private static unsafe string? FinalPath(SafeFileHandle handle, uint flags)
    {
        var buffer = new char[MaximumPath];
        uint length;
        fixed (char* pointer = buffer) { length = GetFinalPathNameByHandle(handle, pointer, MaximumPath, flags); }
        return length is 0 or >= MaximumPath ? null : new string(buffer, 0, (int)length);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HandleInfo
    {
        internal uint Attributes;
        internal uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint sharing,
        nint security, uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateDirectory(string path, nint security);

    [LibraryImport("kernel32.dll", EntryPoint = "GetDriveTypeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetDriveType(string root);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetFileInformationByHandle(SafeFileHandle handle, HandleInfo* information);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static unsafe partial uint GetFinalPathNameByHandle(SafeFileHandle handle, char* path, uint length, uint flags);
}
