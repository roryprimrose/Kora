using System.Runtime.InteropServices;

namespace Kora.Windows.Screen;

/// <summary>Read-only service control manager interop for the service inventory.</summary>
internal static unsafe partial class ServiceControlNative
{
    public const uint ManagerConnect = 0x0001;
    public const uint ManagerEnumerateService = 0x0004;
    public const uint ServiceQueryConfig = 0x0001;
    public const int EnumerateProcessInformation = 0;
    public const uint Win32Services = 0x30;
    public const uint AllStates = 0x3;
    public const int MoreData = 234;
    public const int InsufficientBuffer = 122;

    [StructLayout(LayoutKind.Sequential)]
    public struct ServiceStatusProcess
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
        public uint ProcessId;
        public uint ServiceFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EnumServiceStatusProcess
    {
        public char* ServiceName;
        public char* DisplayName;
        public ServiceStatusProcess Status;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QueryServiceConfigHeader
    {
        public uint ServiceType;
        public uint StartType;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "OpenSCManagerW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    public static partial nint OpenSCManager(string? machine, string? database, uint access);
    [LibraryImport("advapi32.dll", EntryPoint = "EnumServicesStatusExW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumServicesStatusEx(nint manager, int level, uint serviceType, uint state, byte* services,
        uint size, out uint needed, out uint returned, ref uint resume, string? group);
    [LibraryImport("advapi32.dll", EntryPoint = "OpenServiceW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    public static partial nint OpenService(nint manager, char* name, uint access);
    [LibraryImport("advapi32.dll", EntryPoint = "QueryServiceConfigW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QueryServiceConfig(nint service, byte* config, uint size, out uint needed);
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseServiceHandle(nint handle);
}
