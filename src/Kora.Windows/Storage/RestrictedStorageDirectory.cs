using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

using Kora.Core.Dependencies;

namespace Kora.Windows.Storage;

internal sealed partial class RestrictedStorageDirectory
{
    internal const string PartitionName = "DurableStorageV1";
    private readonly SecurityIdentifier user;
    private readonly string localRoot;
    private readonly bool includeKeys;
    private readonly bool includeArtifacts;

    internal RestrictedStorageDirectory(IApplicationDataPaths paths, bool includeKeys = true, string? partitionName = null)
        : this(paths, paths?.LocalRoot ?? throw new ArgumentNullException(nameof(paths)), includeKeys, partitionName, includeArtifacts: true)
    {
    }

    private RestrictedStorageDirectory(IApplicationDataPaths paths, string suppliedRoot,
        bool includeKeys, string? partitionName, bool includeArtifacts)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Durable storage requires Windows.");
        }

        using var identity = WindowsIdentity.GetCurrent();
        user = identity.User ?? throw new InvalidOperationException("The current Windows profile is unavailable.");
        if (string.IsNullOrWhiteSpace(suppliedRoot))
        {
            throw new InvalidDataException("The supplied local storage root is missing.");
        }
        if (!Path.IsPathFullyQualified(suppliedRoot) || suppliedRoot.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Durable storage requires a supplied absolute local path.");
        }

        localRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(suppliedRoot));
        var volume = Path.GetPathRoot(localRoot) ?? throw new InvalidDataException("The storage volume is unknown.");
        if (new DriveInfo(volume).DriveType != DriveType.Fixed
            || string.Equals(localRoot, volume, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Durable storage requires a local fixed-volume application directory.");
        }

        this.includeKeys = includeKeys;
        this.includeArtifacts = includeArtifacts;
        var partition = partitionName ?? (includeKeys ? PartitionName : "HostStorageV1");
        if (string.IsNullOrWhiteSpace(partition) || partition is "." or ".."
            || partition.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("A partition must be a single local directory name.", nameof(partitionName));
        }
        Root = Path.Combine(localRoot, partition);
        Keys = Path.Combine(Root, "Keys");
        Artifacts = Path.Combine(Root, "Artifacts");
    }

    internal string Root { get; }
    internal string Keys { get; }
    internal string Artifacts { get; }

    internal void CreateNew()
    {
        VerifyLocalRoot();
        CreateRestrictedDirectory(Root, user);
        VerifyDirectory(Root);
        if (includeKeys)
        {
            CreateRestrictedDirectory(Keys, user);
        }
        if (includeArtifacts) { CreateRestrictedDirectory(Artifacts, user); }
        Verify();
    }

    internal void Verify() => Verify(new HashSet<string>(StringComparer.Ordinal));

    internal void VerifyPartitionRoot()
    {
        VerifyLocalRoot();
        VerifyDirectory(Root);
    }

    internal void VerifyArtifacts() => VerifyDirectory(Artifacts);

    // One verification pass checks each distinct path once; later walks in the same pass stop at a path it already checked.
    internal void Verify(HashSet<string> checkedPaths)
    {
        VerifyLocalRoot(checkedPaths);
        VerifyDirectory(Root, checkedPaths);
        if (includeKeys)
        {
            VerifyDirectory(Keys, checkedPaths);
        }
        if (includeArtifacts) { VerifyDirectory(Artifacts, checkedPaths); }
    }

    internal FileStream AcquireLease() => AcquireBoundedLease(requireExisting: false, CancellationToken.None);

    internal bool HasExistingPartition()
    {
        VerifyLocalRoot();
        return EntryExists(Root);
    }

    internal FileStream AcquireBoundedLease(bool requireExisting, CancellationToken cancellationToken)
    {
        Verify();
        var path = Path.Combine(Root, "operation.lock");
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return OpenLease(path, requireExisting);
            }
            catch (IOException exception) when ((exception.HResult & 0xffff) is 32 or 33)
            {
                if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(5))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new StorageLeaseTimeoutException(exception);
                }
                // This is bounded blocking admission, not a queued background writer.
                if (cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(20)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
        }
    }

    private FileStream OpenLease(string path, bool requireExisting)
    {
        var exists = EntryExists(path);
        if (!exists && requireExisting)
        {
            throw new InvalidDataException("An existing storage partition is missing its admission lease.");
        }
        if (exists)
        {
            VerifyFile(path);
        }
        var lease = exists
            ? new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
            : CreateNewFile(path);
        var admitted = false;
        try
        {
            VerifyFile(path);
            admitted = true;
            return lease;
        }
        finally
        {
            if (!admitted)
            {
                lease.Dispose();
            }
        }
    }

    internal void VerifyFile(string path) => VerifyFile(path, checkedPaths: null);

    internal void VerifyFile(string path, HashSet<string>? checkedPaths)
    {
        VerifyOwnedPath(path);
        RejectReparseAncestors(path, checkedPaths);
        var info = new FileInfo(path);
        if (info.Attributes.HasFlag(FileAttributes.Directory))
        {
            throw new InvalidDataException("A managed storage file is a directory.");
        }
        VerifyPermissions(info.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner),
            requireProtected: true, allowSystemAdministrators: false);
    }

    internal FileStream CreateNewFile(string path, FileOptions options = FileOptions.None)
    {
        Verify();
        VerifyOwnedPath(path);
        RejectReparseAncestors(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var security = new FileSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        // Elevated tokens may default to Administrators ownership; specify the user before any bytes are written.
        var stream = new FileInfo(path).Create(FileMode.CreateNew,
            FileSystemRights.Read | FileSystemRights.Write, FileShare.None, 4096, options, security);
        var admitted = false;
        try
        {
            VerifyFile(path);
            admitted = true;
            return stream;
        }
        finally
        {
            if (!admitted)
            {
                stream.Dispose();
            }
        }
    }

    private void VerifyOwnedPath(string path)
    {
        if (!Path.GetFullPath(path).StartsWith(string.Concat(Root, Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("A managed storage file is outside its owned partition.");
        }
    }

    internal static void CreateRestrictedDirectory(string path, SecurityIdentifier owner)
    {
        var security = new DirectorySecurity();
        security.SetOwner(owner);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        var descriptor = security.GetSecurityDescriptorBinaryForm();
        var memory = Marshal.AllocHGlobal(descriptor.Length);
        try
        {
            Marshal.Copy(descriptor, 0, memory, descriptor.Length);
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = memory,
            };
            // CREATE_NEW semantics: never repair or change an existing user's directory.
            if (!CreateDirectory(path, ref attributes))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "A new restricted storage directory could not be created.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    private void VerifyLocalRoot(HashSet<string>? checkedPaths = null)
    {
        RejectReparseAncestors(localRoot, checkedPaths);
        VerifyPermissions(new DirectoryInfo(localRoot).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner),
            requireProtected: false, allowSystemAdministrators: true);
    }

    private void VerifyDirectory(string path, HashSet<string>? checkedPaths = null)
    {
        RejectReparseAncestors(path, checkedPaths);
        VerifyPermissions(new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner),
            requireProtected: true, allowSystemAdministrators: false);
    }

    internal void VerifyPermissions(FileSystemSecurity security, bool requireProtected, bool allowSystemAdministrators)
    {
        if (!user.Equals(security.GetOwner(typeof(SecurityIdentifier)))
            || requireProtected && !security.AreAccessRulesProtected)
        {
            throw new UnauthorizedAccessException("The storage owner or ACL protection is invalid.");
        }

        var hasUserFullControl = false;
        foreach (var rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            if (rule is not FileSystemAccessRule access || access.IdentityReference is not SecurityIdentifier sid
                || access.AccessControlType != AccessControlType.Allow)
            {
                throw new UnauthorizedAccessException("The effective storage ACL is not recognized.");
            }
            var isUser = user.Equals(sid);
            var isTrustedSystem = allowSystemAdministrators
                && (sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
                    || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
            if (!isUser && !isTrustedSystem)
            {
                throw new UnauthorizedAccessException("The storage ACL grants access outside the current profile.");
            }
            hasUserFullControl |= isUser
                && (access.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl
                && (access.PropagationFlags & PropagationFlags.InheritOnly) == PropagationFlags.None;
        }

        // Inspect all actual ACEs, including inheritance, rather than trusting a path or a named rule.
        if (!hasUserFullControl)
        {
            throw new UnauthorizedAccessException("The current profile lacks effective storage control.");
        }
    }

    internal static void RejectReparseAncestors(string path) => RejectReparseAncestors(path, checkedPaths: null);

    internal static void RejectReparseAncestors(string path, HashSet<string>? checkedPaths)
    {
        string? current = path;
        // A path is recorded only after it passed, and every recorded path's ancestors were checked in the same pass.
        while (current is not null && checkedPaths?.Contains(current) != true)
        {
            if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new UnauthorizedAccessException("Reparse points are not admitted in managed storage paths.");
            }
            checkedPaths?.Add(current);
            current = Path.GetDirectoryName(current);
        }
    }

    internal static bool EntryExists(string path)
    {
        try
        {
            // File.Exists hides access errors and may report dangling links as absent.
            _ = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        internal int Length;
        internal IntPtr SecurityDescriptor;
        internal int InheritHandle;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateDirectory(string path, ref SecurityAttributes attributes);
}
