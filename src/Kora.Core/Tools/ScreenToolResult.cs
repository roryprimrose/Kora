using Kora.Core.Screen;

namespace Kora.Core.Tools;

/// <summary>Exactly one populated member per reply; the member matches the requested tool.</summary>
public sealed record ScreenToolResult(
    ScreenCaptureObservation? Capture = null,
    IReadOnlyList<MonitorObservation>? Monitors = null,
    InventoryPage<ApplicationWindowRecord>? Applications = null,
    InventoryPage<ProcessRecord>? Processes = null,
    InventoryPage<ServiceRecord>? Services = null);
