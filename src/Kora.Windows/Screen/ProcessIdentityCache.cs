using System.ComponentModel;
using System.Diagnostics;

namespace Kora.Windows.Screen;

/// <summary>Per-snapshot process name and file-description lookup. Image paths are read internally and never returned.</summary>
internal sealed unsafe class ProcessIdentityCache
{
    private const string UnknownProcess = "unknown";
    private readonly Dictionary<int, string> names = [];
    private readonly Dictionary<int, string?> descriptions = [];
    private readonly Dictionary<string, string?> descriptionsByImage = new(StringComparer.OrdinalIgnoreCase);

    public string NameOf(int processId)
    {
        if (names.TryGetValue(processId, out var cached))
        {
            return cached;
        }
        string name;
        try
        {
            using var process = Process.GetProcessById(processId);
            name = DisplayText.Clean(process.ProcessName, DisplayText.MaximumNameLength);
        }
        catch (Exception exception) when (IsProcessAccessFailure(exception))
        {
            name = string.Empty;
        }
        name = name.Length == 0 ? UnknownProcess : name;
        names[processId] = name;
        return name;
    }

    public string ApplicationNameOf(int processId) => DescriptionOf(processId) ?? NameOf(processId);

    public string? DescriptionOf(int processId)
    {
        if (descriptions.TryGetValue(processId, out var cached))
        {
            return cached;
        }
        var image = ImagePathOf(processId);
        string? description = null;
        if (image is not null && !descriptionsByImage.TryGetValue(image, out description))
        {
            description = ReadDescription(image);
            descriptionsByImage[image] = description;
        }
        descriptions[processId] = description;
        return description;
    }

    public static bool IsProcessAccessFailure(Exception exception) => exception is ArgumentException
        or InvalidOperationException or Win32Exception or NotSupportedException or UnauthorizedAccessException;

    private static string? ReadDescription(string image)
    {
        try
        {
            var description = DisplayText.Clean(FileVersionInfo.GetVersionInfo(image).FileDescription,
                DisplayText.MaximumNameLength);
            return description.Length == 0 ? null : description;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static string? ImagePathOf(int processId)
    {
        if (processId <= 0)
        {
            return null;
        }
        var handle = ScreenNative.OpenProcess(ScreenNative.QueryLimitedInformation, false, (uint)processId);
        if (handle == 0)
        {
            return null;
        }
        try
        {
            const int capacity = 1024;
            var buffer = stackalloc char[capacity];
            var length = (uint)capacity;
            return ScreenNative.QueryFullProcessImageName(handle, 0, buffer, ref length) && length > 0
                ? new string(buffer, 0, (int)length)
                : null;
        }
        finally
        {
            ScreenNative.CloseHandle(handle);
        }
    }
}
