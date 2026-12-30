using Kora.Core.Commands;

namespace Kora.Core.Tools;

public static class SurfaceVisibilityTool
{
    public const string Id = "presentation.visibility";
    public const string Policy = "Only on the user's direct request, show or hide Kora's dots (presence) or current Chat/Workbench window now. No settings changes.";
    public static CapabilityDescriptor Descriptor { get; } = new(Id, 1, CapabilityInputShape.SurfaceVisibility,
        CapabilityOutputShape.Descriptor, CapabilityEffect.NativePresentation, CapabilityAvailability.Available,
        Array.AsReadOnly<CapabilityLane>([CapabilityLane.Execution]), new(128, 1, 1024));

    public static string Name(SurfaceVisibility action) => action switch
    {
        SurfaceVisibility.ShowPresence => "show-presence",
        SurfaceVisibility.HidePresence => "hide-presence",
        SurfaceVisibility.ShowWindow => "show-window",
        SurfaceVisibility.HideWindow => "hide-window",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    internal static IReadOnlyList<SurfaceVisibility> Actions { get; } = Array.AsReadOnly(Enum.GetValues<SurfaceVisibility>());
}
