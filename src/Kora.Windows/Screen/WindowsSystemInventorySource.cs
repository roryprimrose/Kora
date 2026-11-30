using System.Buffers;
using System.Diagnostics;
using System.Runtime.InteropServices;

using Kora.Core.Screen;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Screen;

/// <summary>
/// Native application, process and service snapshots. Never reads command lines, user names or returns image paths;
/// per-item access failures become null or "Unknown" fields, while whole-snapshot failures surface as
/// <see cref="InvalidOperationException"/>.
/// </summary>
public sealed unsafe partial class WindowsSystemInventorySource : ISystemInventorySource
{
    private const string UnknownStartType = "Unknown";
    private const int MaximumServiceBufferBytes = 16 * 1024 * 1024;
    private const int MaximumServiceConfigBytes = 64 * 1024;
    private static readonly ActivitySource ActivitySource =
        new("Kora.Windows", typeof(WindowsSystemInventorySource).Assembly.GetName().Version!.ToString());
    private readonly ILogger<WindowsSystemInventorySource> logger;

    public WindowsSystemInventorySource(ILogger<WindowsSystemInventorySource> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        this.logger = logger;
    }

    public Task<IReadOnlyList<ApplicationWindowRecord>> GetApplicationsAsync(CancellationToken cancellationToken) =>
        RunAsync("system.applications.list", Applications, cancellationToken);

    public Task<IReadOnlyList<ProcessRecord>> GetProcessesAsync(CancellationToken cancellationToken) =>
        RunAsync("system.processes.list", Processes, cancellationToken);

    public Task<IReadOnlyList<ServiceRecord>> GetServicesAsync(CancellationToken cancellationToken) =>
        RunAsync("system.services.list", Services, cancellationToken);

    private InventorySnapshot<ApplicationWindowRecord> Applications(CancellationToken token)
    {
        var monitors = DesktopEnumerator.Monitors().ToDictionary(monitor => monitor.Handle, monitor => monitor.Monitor.Number);
        var foreground = ScreenNative.GetForegroundWindow();
        var records = DesktopEnumerator.Windows(true, new ProcessIdentityCache(), token)
            .Select(window => new ApplicationWindowRecord(window.Window.ApplicationName, window.Window.ProcessName,
                window.Window.ProcessId, window.Window.Title,
                monitors.TryGetValue(ScreenNative.MonitorFromWindow(window.Handle, ScreenNative.MonitorDefaultToNull),
                    out var number) ? number : null,
                window.Handle == foreground))
            .ToArray();
        return new(records, 0);
    }

    private InventorySnapshot<ProcessRecord> Processes(CancellationToken token)
    {
        var identities = new ProcessIdentityCache();
        var titles = new Dictionary<int, string>();
        foreach (var window in DesktopEnumerator.Windows(true, identities, token))
        {
            titles.TryAdd(window.Window.ProcessId, window.Window.Title);
        }
        var records = new List<ProcessRecord>();
        var unavailable = 0;
        var processes = Process.GetProcesses();
        try
        {
            foreach (var process in processes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var id = process.Id;
                    var name = DisplayText.Clean(process.ProcessName, DisplayText.MaximumNameLength);
                    var workingSet = process.WorkingSet64 / (1024 * 1024);
                    var started = StartOf(process);
                    var description = identities.DescriptionOf(id);
                    unavailable += started is null || description is null ? 1 : 0;
                    records.Add(new(name.Length == 0 ? "unknown" : name, id, description, titles.GetValueOrDefault(id),
                        workingSet, started));
                }
                catch (Exception exception) when (ProcessIdentityCache.IsProcessAccessFailure(exception))
                {
                    // The process exited between the snapshot and the read.
                    unavailable++;
                }
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
        return new(records, unavailable);
    }

    private static DateTimeOffset? StartOf(Process process)
    {
        try
        {
            return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception exception) when (ProcessIdentityCache.IsProcessAccessFailure(exception))
        {
            return null;
        }
    }

    private InventorySnapshot<ServiceRecord> Services(CancellationToken token)
    {
        var manager = ServiceControlNative.OpenSCManager(null, null,
            ServiceControlNative.ManagerConnect | ServiceControlNative.ManagerEnumerateService);
        if (manager == 0)
        {
            throw ScreenNative.Failure("Service control manager connection");
        }
        try
        {
            var records = new List<ServiceRecord>();
            var unavailable = 0;
            var buffer = new byte[64 * 1024];
            uint resume = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                bool completed;
                uint needed;
                fixed (byte* pointer = buffer)
                {
                    completed = ServiceControlNative.EnumServicesStatusEx(manager,
                        ServiceControlNative.EnumerateProcessInformation, ServiceControlNative.Win32Services,
                        ServiceControlNative.AllStates, pointer, (uint)buffer.Length, out needed, out var returned,
                        ref resume, null);
                    if (!completed && Marshal.GetLastPInvokeError() != ServiceControlNative.MoreData)
                    {
                        throw ScreenNative.Failure("Service enumeration");
                    }
                    var entries = (ServiceControlNative.EnumServiceStatusProcess*)pointer;
                    for (var index = 0; index < returned; index++)
                    {
                        var record = Describe(manager, entries[index]);
                        if (record is not null)
                        {
                            unavailable += string.Equals(record.StartType, UnknownStartType, StringComparison.Ordinal) ? 1 : 0;
                            records.Add(record);
                        }
                    }
                }
                if (completed)
                {
                    return new(records, unavailable);
                }
                if (needed > buffer.Length)
                {
                    if (needed > MaximumServiceBufferBytes)
                    {
                        throw new InvalidOperationException("The service inventory exceeds the native buffer bound.");
                    }
                    buffer = new byte[needed];
                }
            }
        }
        finally
        {
            ServiceControlNative.CloseServiceHandle(manager);
        }
    }

    private static ServiceRecord? Describe(nint manager, ServiceControlNative.EnumServiceStatusProcess entry)
    {
        if (entry.ServiceName is null)
        {
            return null;
        }
        var name = DisplayText.Clean(new string(entry.ServiceName), DisplayText.MaximumNameLength);
        if (name.Length == 0)
        {
            return null;
        }
        var displayName = entry.DisplayName is null
            ? string.Empty
            : DisplayText.Clean(new string(entry.DisplayName), DisplayText.MaximumTitleLength);
        return new(name, displayName.Length == 0 ? name : displayName, StatusOf(entry.Status.CurrentState),
            StartTypeOf(manager, entry.ServiceName));
    }

    private static string StatusOf(uint state) => state switch
    {
        1 => "Stopped",
        2 => "StartPending",
        3 => "StopPending",
        4 => "Running",
        5 => "ContinuePending",
        6 => "PausePending",
        7 => "Paused",
        _ => "Unknown",
    };

    private static string StartTypeOf(nint manager, char* name)
    {
        var service = ServiceControlNative.OpenService(manager, name, ServiceControlNative.ServiceQueryConfig);
        if (service == 0)
        {
            return UnknownStartType;
        }
        try
        {
            if (ServiceControlNative.QueryServiceConfig(service, null, 0, out var needed)
                || Marshal.GetLastPInvokeError() != ServiceControlNative.InsufficientBuffer
                || needed < sizeof(ServiceControlNative.QueryServiceConfigHeader) || needed > MaximumServiceConfigBytes)
            {
                return UnknownStartType;
            }
            var buffer = ArrayPool<byte>.Shared.Rent((int)needed);
            try
            {
                fixed (byte* pointer = buffer)
                {
                    if (!ServiceControlNative.QueryServiceConfig(service, pointer, needed, out _))
                    {
                        return UnknownStartType;
                    }
                    return ((ServiceControlNative.QueryServiceConfigHeader*)pointer)->StartType switch
                    {
                        0 => "Boot",
                        1 => "System",
                        2 => "Automatic",
                        3 => "Manual",
                        4 => "Disabled",
                        _ => UnknownStartType,
                    };
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
        }
        finally
        {
            ServiceControlNative.CloseServiceHandle(service);
        }
    }

    private Task<IReadOnlyList<T>> RunAsync<T>(string operation, Func<CancellationToken, InventorySnapshot<T>> work,
        CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            using var activity = ActivitySource.StartActivity(operation);
            activity?.SetStatus(ActivityStatusCode.Error);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var snapshot = DesktopEnumerator.RunPerMonitorAware(() => work(cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                InventoryCompleted(logger, operation, snapshot.Records.Count, snapshot.Unavailable);
                activity?.SetStatus(ActivityStatusCode.Ok);
                return snapshot.Records;
            }
            catch (InvalidOperationException exception)
            {
                InventoryFailed(logger, operation, exception.GetType().Name);
                throw;
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or ArgumentException))
            {
                InventoryFailed(logger, operation, exception.GetType().Name);
                throw new InvalidOperationException(
                    $"Native inventory '{operation}' failed. Failure type: {exception.GetType().Name}", exception);
            }
        }, cancellationToken);

    private sealed record InventorySnapshot<T>(IReadOnlyList<T> Records, int Unavailable);
}
