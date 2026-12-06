using System.ComponentModel;
using System.Runtime.InteropServices;

using Kora.Core.Voice;
using Kora.Windows.Diagnostics;

using Microsoft.Extensions.Logging;

using NAudio.CoreAudioApi;

namespace Kora.Windows.Audio;

/// <summary>
/// Describes audio endpoints by the physical device that hosts them. Windows reports almost every capture
/// endpoint with the generic microphone form factor, so a microphone's kind is inferred from the endpoint's device
/// container: the local computer container is built in, a container with a camera is a webcam and a container with
/// headphone output is a headset. Playback endpoints report a usable form factor directly. Both share the same
/// USB and Bluetooth connection rules.
/// </summary>
internal sealed partial class WindowsAudioEndpointClassification
{
    private const uint SpeakersFormFactor = 1;
    private const uint HeadphonesFormFactor = 3;
    private const uint HeadsetFormFactor = 5;
    private const uint DisplayAudioFormFactor = 9;
    private const uint PresentInterfaces = 0;
    private const uint Success = 0;
    private const uint BufferSmall = 0x1A;
    private static readonly Guid LocalComputerContainer = new("00000000-0000-0000-ffff-ffffffffffff");
    private static readonly Guid VideoCameraInterface = new("e5323777-f976-4f5b-9b55-b94699c46e44");
    private static readonly PropertyKey ContainerIdKey = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);
    private static readonly PropertyKey EnumeratorNameKey = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
    private static readonly string[] BluetoothEnumerators = ["BTHENUM", "BTHHFENUM", "BTHLEDEVICE", "BTHLE"];
    private readonly HashSet<Guid> headsetContainers;
    private readonly HashSet<Guid> cameraContainers;

    private WindowsAudioEndpointClassification(HashSet<Guid> headsetContainers, HashSet<Guid> cameraContainers)
    {
        this.headsetContainers = headsetContainers;
        this.cameraContainers = cameraContainers;
    }

    internal static WindowsAudioEndpointClassification Observe(MMDeviceEnumerator enumerator, ILogger logger)
    {
        var headsets = new HashSet<Guid>();
        foreach (var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (endpoint)
            {
                if (ReadFormFactor(endpoint) is HeadphonesFormFactor or HeadsetFormFactor
                    && ReadContainer(endpoint) is { } container)
                {
                    headsets.Add(container);
                }
            }
        }

        HashSet<Guid> cameras;
        try
        {
            cameras = ReadCameraContainers();
        }
        catch (Win32Exception exception)
        {
            WindowsLog.Error(logger, exception, "Identifying camera microphones");
            cameras = [];
        }

        return new(headsets, cameras);
    }

    internal MicrophoneDevice Describe(MMDevice endpoint)
    {
        var (container, formFactor, enumeratorName, interfaceName) = Read(endpoint);
        var (kind, connection) = Classify(container, formFactor, enumeratorName, interfaceName);
        return new MicrophoneDevice(endpoint.ID, endpoint.FriendlyName, Kind: kind, Connection: connection);
    }

    internal (MicrophoneKind Kind, AudioDeviceConnection Connection) Classify(Guid? container, uint? formFactor,
        string? enumeratorName, string? interfaceName)
    {
        var connection = ClassifyConnection(enumeratorName, interfaceName);
        var kind = container == LocalComputerContainer ? MicrophoneKind.BuiltIn
            : container is { } owner && cameraContainers.Contains(owner) ? MicrophoneKind.Webcam
            : formFactor == HeadsetFormFactor || container is { } shared && headsetContainers.Contains(shared)
                ? MicrophoneKind.Headset
            : MicrophoneKind.Microphone;
        return (kind, kind == MicrophoneKind.BuiltIn ? AudioDeviceConnection.Unknown : connection);
    }

    /// <summary>Describes a playback endpoint; the device list and the Windows default use this so they compare equal.</summary>
    internal static AudioOutputDevice DescribeOutput(MMDevice endpoint, bool isMuted)
    {
        var (container, formFactor, enumeratorName, interfaceName) = Read(endpoint);
        var (kind, connection) = ClassifyOutput(container, formFactor, enumeratorName, interfaceName);
        return new AudioOutputDevice(endpoint.ID, endpoint.FriendlyName, isMuted, Kind: kind, Connection: connection);
    }

    internal static (AudioOutputKind Kind, AudioDeviceConnection Connection) ClassifyOutput(Guid? container, uint? formFactor,
        string? enumeratorName, string? interfaceName)
    {
        var kind = formFactor switch
        {
            HeadphonesFormFactor => AudioOutputKind.Headphones,
            HeadsetFormFactor => AudioOutputKind.Headset,
            DisplayAudioFormFactor => AudioOutputKind.Display,
            SpeakersFormFactor when container == LocalComputerContainer => AudioOutputKind.BuiltIn,
            _ => AudioOutputKind.Speakers,
        };
        return (kind, kind is AudioOutputKind.BuiltIn or AudioOutputKind.Display ? AudioDeviceConnection.Unknown
            : ClassifyConnection(enumeratorName, interfaceName));
    }

    private static AudioDeviceConnection ClassifyConnection(string? enumeratorName, string? interfaceName) =>
        string.Equals(enumeratorName, "USB", StringComparison.OrdinalIgnoreCase)
            ? AudioDeviceConnection.Usb
            : BluetoothEnumerators.Contains(enumeratorName, StringComparer.OrdinalIgnoreCase)
                || interfaceName?.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) == true
                ? AudioDeviceConnection.Bluetooth
                : AudioDeviceConnection.Unknown;

    private static (Guid? Container, uint? FormFactor, string? EnumeratorName, string? InterfaceName) Read(MMDevice endpoint)
    {
        var properties = endpoint.Properties;
        var interfaceName = properties.Contains(PropertyKeys.PKEY_DeviceInterface_FriendlyName)
            ? properties[PropertyKeys.PKEY_DeviceInterface_FriendlyName].Value as string
            : null;
        var enumeratorName = properties.Contains(EnumeratorNameKey) ? properties[EnumeratorNameKey].Value as string : null;
        return (ReadContainer(endpoint), ReadFormFactor(endpoint), enumeratorName, interfaceName);
    }

    internal static WindowsAudioEndpointClassification Create(IEnumerable<Guid> headsetContainers, IEnumerable<Guid> cameraContainers) =>
        new([.. headsetContainers], [.. cameraContainers]);

    private static uint? ReadFormFactor(MMDevice endpoint) =>
        endpoint.Properties.Contains(PropertyKeys.PKEY_AudioEndpoint_FormFactor)
        && endpoint.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value is uint formFactor
            ? formFactor : null;

    private static Guid? ReadContainer(MMDevice endpoint) =>
        endpoint.Properties.Contains(ContainerIdKey) && endpoint.Properties[ContainerIdKey].Value is Guid container
            ? container : null;

    private static unsafe HashSet<Guid> ReadCameraContainers()
    {
        var category = VideoCameraInterface;
        char[] list;
        uint result;
        do
        {
            result = CM_Get_Device_Interface_List_Size(out var length, ref category, null, PresentInterfaces);
            ThrowIfFailed(result, "CM_Get_Device_Interface_List_Size");
            list = new char[length];
            fixed (char* buffer = list)
            {
                result = CM_Get_Device_Interface_List(ref category, null, buffer, length, PresentInterfaces);
            }
        }
        while (result == BufferSmall);
        ThrowIfFailed(result, "CM_Get_Device_Interface_List");

        var containers = new HashSet<Guid>();
        foreach (var path in new string(list).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ReadInterfaceInstanceId(path) is { } instanceId
                && CM_Locate_DevNode(out var node, instanceId, 0) == Success
                && ReadNodeContainer(node) is { } container)
            {
                containers.Add(container);
            }
        }

        return containers;
    }

    private static unsafe string? ReadInterfaceInstanceId(string path)
    {
        var key = new DevicePropertyKey(new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), 256);
        uint size = 0;
        var result = CM_Get_Device_Interface_Property(path, ref key, out _, null, ref size, 0);
        if (result != BufferSmall || size == 0) { return null; }
        var value = new byte[size];
        fixed (byte* buffer = value)
        {
            result = CM_Get_Device_Interface_Property(path, ref key, out _, buffer, ref size, 0);
        }

        return result == Success ? MemoryMarshal.Cast<byte, char>(value).ToString().TrimEnd('\0') : null;
    }

    private static unsafe Guid? ReadNodeContainer(uint node)
    {
        var key = new DevicePropertyKey(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);
        Guid container;
        var size = (uint)sizeof(Guid);
        var result = CM_Get_DevNode_Property(node, ref key, out _, (byte*)&container, ref size, 0);
        return result == Success && size == sizeof(Guid) ? container : null;
    }

    private static void ThrowIfFailed(uint result, string operation)
    {
        if (result != Success)
        {
            throw new Win32Exception((int)CM_MapCrToWin32Err(result, 0), operation + " failed.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct DevicePropertyKey(Guid Category, uint Id);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_Interface_List_Size(out uint length, ref Guid category, string? deviceId, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint CM_Get_Device_Interface_List(ref Guid category, string? deviceId, char* buffer, uint length, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_PropertyW", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint CM_Get_Device_Interface_Property(string path, ref DevicePropertyKey key, out uint type,
        byte* buffer, ref uint size, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Locate_DevNode(out uint node, string deviceId, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static unsafe partial uint CM_Get_DevNode_Property(uint node, ref DevicePropertyKey key, out uint type,
        byte* buffer, ref uint size, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_MapCrToWin32Err(uint result, uint defaultError);
}
