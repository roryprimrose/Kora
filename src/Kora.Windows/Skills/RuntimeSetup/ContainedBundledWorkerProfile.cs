using System.ComponentModel;
using System.Runtime.InteropServices;
using Kora.Core.Skills;

namespace Kora.Windows.Skills.RuntimeSetup;

internal sealed partial class ContainedBundledWorkerProfile
{
    private readonly Lock gate = new();
    private BundledRuntimeInstallation? installation;
    private BundledWorkerProfile? profile;

    internal BundledWorkerProfile? Resolve(BundledRuntimeInspection state)
    {
        lock (gate) { return ResolveCore(state); }
    }

    private BundledWorkerProfile? ResolveCore(BundledRuntimeInspection state)
    {
        if (state.Preparation != BundledRuntimePreparation.Prepared || state.Installation is not { } current)
        { installation = null; profile = null; return null; }
        if (!ReferenceEquals(installation, current))
        {
            if (DeriveAppContainerSidFromAppContainerName("Kora.Contained.FixedWorker." + Guid.NewGuid().ToString("N"), out var sid) != 0)
            { throw new Win32Exception("The contained worker AppContainer identity could not be derived."); }
            try
            {
                if (!ConvertSidToStringSid(sid, out var text))
                { throw new Win32Exception(Marshal.GetLastWin32Error()); }
                try
                {
                    var identity = Marshal.PtrToStringUni(text)
                        ?? throw new InvalidDataException("The worker AppContainer identity is unavailable.");
                    var executable = current.Files.Single(file => string.Equals(file.Name, "pwsh.exe", StringComparison.OrdinalIgnoreCase));
                    profile = new(current.Executable, executable.Digest, identity, current.InventoryDigest);
                    installation = current;
                }
                finally { LocalFree(text); }
            }
            finally { FreeSid(sid); }
        }
        return profile;
    }

    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DeriveAppContainerSidFromAppContainerName(string name, out nint sid);
    [LibraryImport("advapi32.dll", EntryPoint = "ConvertSidToStringSidW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertSidToStringSid(nint sid, out nint text);
    [LibraryImport("advapi32.dll")]
    private static partial nint FreeSid(nint sid);
    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
