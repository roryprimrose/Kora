using System.Buffers;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Kora.Core.Diagnostics;
using Kora.Windows.Coordination;
using Kora.Windows.Storage;
using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.Dependencies;

/// <summary>Read-only identity checks. Never discovers a substitute process, starts a server or installs a runtime.</summary>
internal static partial class WindowsOllamaToolProcessObservation
{
    private const long MaximumExecutableBytes = 268435456;
    private const int ExecutableReadSize = 256 * 1024;
    private static readonly NativePlatform Native = new();

    internal enum Check
    {
        Verified, Ipv4Listener, Ipv6Listener, ListenerOwner, OpenProcess, ImagePath, CreationTime,
        ProcessToken, User, Session, ProcessLifetime, Executable, Digest,
    }

    internal readonly record struct Observation(WindowsOllamaRuntimeIdentity? Identity, Check Stage, int NativeError = 0);

    internal static Task<bool> IsCurrentAsync(WindowsOllamaToolEndpointBinding binding, CancellationToken token) =>
        IsCurrentAsync(new WindowsOllamaRuntimeIdentity(binding.ProcessId, binding.ProcessStartedAt,
            binding.ExecutablePath, binding.ExecutableSha256), token);

    internal static async Task<bool> IsCurrentAsync(WindowsOllamaRuntimeIdentity binding, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return (await ObserveAsync(binding, token).ConfigureAwait(false)).Identity is not null;
    }

    internal static async Task<Observation> ObserveAsync(WindowsOllamaRuntimeIdentity? expected, CancellationToken token,
        IPlatform? platform = null)
    {
        using var timing = ModelDispatchTiming.Begin(ModelDispatchStage.OllamaProcessProof, token);
        var observation = await ObserveCoreAsync(expected, platform, token).ConfigureAwait(false);
        if (observation.Identity is not null) { timing?.Complete(); }
        return observation;
    }

    private static async Task<Observation> ObserveCoreAsync(WindowsOllamaRuntimeIdentity? expected, IPlatform? platform,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        platform ??= Native;
        var stage = Check.Ipv4Listener;
        int Listener()
        {
            stage = Check.Ipv4Listener;
            var owner = ListenerOwner(platform.Listeners(2));
            if (owner == 0) { return 0; }
            stage = Check.Ipv6Listener;
            return HasNoIpv6Listener(platform.Listeners(23)) ? owner : 0;
        }

        try
        {
            var pid = Listener();
            if (pid == 0) { return new(null, stage); }
            if (expected is not null && pid != expected.ProcessId) { return new(null, Check.ListenerOwner); }

            // Keep the same handle across the hash. Reading the image name requires neither module enumeration
            // nor permission to read the server's memory.
            stage = Check.OpenProcess;
            using var process = platform.OpenProcess(CoordinationNative.QueryLimitedInformation | CoordinationNative.Synchronize, pid);
            if (process.IsInvalid) { return new(null, stage, Marshal.GetLastPInvokeError()); }
            stage = Check.ImagePath;
            var path = platform.InstalledPath;
            if (!string.Equals(platform.ImagePath(process), path, StringComparison.OrdinalIgnoreCase)
                || expected is not null && !string.Equals(expected.ExecutablePath, path, StringComparison.OrdinalIgnoreCase))
            { return new(null, stage); }
            stage = Check.CreationTime;
            var startedAt = platform.CreationTime(process);
            if (expected is not null && startedAt != expected.StartedAt) { return new(null, stage); }
            stage = Check.ProcessToken;
            var owner = platform.Owner(process);
            var current = platform.CurrentUser();
            if (string.IsNullOrEmpty(current.Sid) || !string.Equals(owner.Sid, current.Sid, StringComparison.Ordinal))
            { return new(null, Check.User); }
            if (owner.Session != current.Session) { return new(null, Check.Session); }
            stage = Check.ProcessLifetime;
            if (!platform.IsAlive(process)) { return new(null, stage); }
            stage = Check.Executable;
            await using var executable = platform.OpenExecutable(path);
            if (executable.Length is <= 0 or > MaximumExecutableBytes) { return new(null, stage); }
            var digest = await HashExecutableAsync(executable, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var hash = Convert.ToHexString(digest);
            if (expected is not null && !string.Equals(hash, expected.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
            { return new(null, Check.Digest); }
            var finalOwner = Listener();
            if (finalOwner == 0) { return new(null, stage); }
            if (finalOwner != pid) { return new(null, Check.ListenerOwner); }
            stage = Check.ProcessLifetime;
            if (!platform.IsAlive(process)) { return new(null, stage); }
            token.ThrowIfCancellationRequested();
            return new(new(pid, startedAt, path, hash), Check.Verified);
        }
        catch (Win32Exception exception) { return new(null, stage, exception.NativeErrorCode); }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new(null, stage);
        }
    }

    private static async Task<byte[]> HashExecutableAsync(Stream executable, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(ExecutableReadSize);
        try
        {
            while (true)
            {
                var read = await executable.ReadAsync(buffer.AsMemory(0, ExecutableReadSize), token).ConfigureAwait(false);
                if (read == 0) { return hash.GetHashAndReset(); }
                hash.AppendData(buffer, 0, read);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    internal interface IPlatform
    {
        string InstalledPath { get; }
        byte[] Listeners(uint family);
        SafeProcessHandle OpenProcess(uint access, int pid);
        string ImagePath(SafeProcessHandle process);
        DateTimeOffset CreationTime(SafeProcessHandle process);
        (string Sid, int Session) Owner(SafeProcessHandle process);
        (string? Sid, int Session) CurrentUser();
        bool IsAlive(SafeProcessHandle process);
        Stream OpenExecutable(string path);
    }

    private sealed class NativePlatform : IPlatform
    {
        public string InstalledPath => WindowsOllamaSetupService.InstalledExecutablePath;
        public byte[] Listeners(uint family) => ReadListeners(family);
        public SafeProcessHandle OpenProcess(uint access, int pid) => CoordinationNative.OpenProcess(access, false, pid);
        public string ImagePath(SafeProcessHandle process) => CoordinationNative.ReadImagePath(process);
        public DateTimeOffset CreationTime(SafeProcessHandle process) =>
            CoordinationNative.GetProcessTimes(process, out var creation, out _, out _, out _)
                ? new DateTimeOffset(DateTime.FromFileTimeUtc(creation)) : throw new Win32Exception(Marshal.GetLastPInvokeError());
        public (string Sid, int Session) Owner(SafeProcessHandle process)
        {
            var (sid, session, _) = CoordinationNative.ReadProcessTokenIdentity(process);
            return (sid, session);
        }
        public (string? Sid, int Session) CurrentUser()
        {
            using var current = Process.GetCurrentProcess();
            using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
            return (identity.User?.Value, current.SessionId);
        }
        public bool IsAlive(SafeProcessHandle process) => CoordinationNative.WaitForSingleObject(process, 0) == 258;
        public Stream OpenExecutable(string path)
        {
            RestrictedStorageDirectory.RejectReparseAncestors(path);
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
    }

    private static unsafe byte[] ReadListeners(uint family)
    {
        const uint insufficientBuffer = 122;
        const uint ownerPidListener = 3;
        uint size = 0;
        var result = GetExtendedTcpTable(null, ref size, false, family, ownerPidListener, 0);
        if (result != insufficientBuffer) { throw new Win32Exception((int)result); }
        if (size is < 4 or > 1_048_576) { throw new InvalidDataException("Invalid TCP listener table size."); }
        var bytes = new byte[size];
        fixed (byte* buffer = bytes)
        {
            result = GetExtendedTcpTable(buffer, ref size, false, family, ownerPidListener, 0);
            if (result != 0) { throw new Win32Exception((int)result); }
        }
        return bytes.AsSpan(0, checked((int)size)).ToArray();
    }

    internal static bool HasNoIpv6Listener(ReadOnlySpan<byte> table)
    {
        const int rowSize = 56;
        if (table.Length < 4) { return false; }
        var count = BinaryPrimitives.ReadUInt32LittleEndian(table);
        if (count > (table.Length - 4) / rowSize) { return false; }
        for (var index = 0; index < count; index++)
        {
            // This exact profile authorizes only the IPv4 endpoint, never an additional dual-stack listener.
            if (BinaryPrimitives.ReadUInt16BigEndian(table[(4 + index * rowSize + 20)..]) == 11434)
            { return false; }
        }
        return true;
    }

    internal static bool MatchesListener(ReadOnlySpan<byte> table, int processId) =>
        processId > 0 && ListenerOwner(table) == processId;

    private static int ListenerOwner(ReadOnlySpan<byte> table)
    {
        const int rowSize = 24;
        if (table.Length < 4) { return 0; }
        var count = BinaryPrimitives.ReadUInt32LittleEndian(table);
        if (count > (table.Length - 4) / rowSize) { return 0; }
        var owner = 0;
        for (var index = 0; index < count; index++)
        {
            var row = table.Slice(4 + index * rowSize, rowSize);
            if (BinaryPrimitives.ReadUInt16BigEndian(row[8..]) != 11434) { continue; }
            if (owner != 0 || BinaryPrimitives.ReadUInt32LittleEndian(row) != 2
                || BinaryPrimitives.ReadUInt32LittleEndian(row[4..]) != 0x0100007F)
            { return 0; }
            owner = BinaryPrimitives.ReadInt32LittleEndian(row[20..]);
            if (owner <= 0) { return 0; }
        }
        return owner;
    }

    [LibraryImport("iphlpapi.dll")]
    private static unsafe partial uint GetExtendedTcpTable(byte* table, ref uint size,
        [MarshalAs(UnmanagedType.Bool)] bool order, uint family, uint tableClass, uint reserved);
}
