namespace Kora.Core.Screen;

/// <summary>One active display. <see cref="Number"/> comes from the GDI device name <c>\\.\DISPLAYn</c>.</summary>
public sealed record DisplayMonitor(int Number, string DeviceName, ScreenRectangle Bounds, bool IsPrimary,
    int ScalePercent, int OrientationDegrees)
{
    public const int MaximumNumber = 64;

    public bool IsValid => Number is >= 1 and <= MaximumNumber && !string.IsNullOrWhiteSpace(DeviceName)
        && DeviceName.Length <= 64 && !Bounds.IsEmpty && ScalePercent is >= 100 and <= 500
        && OrientationDegrees is 0 or 90 or 180 or 270;
}
