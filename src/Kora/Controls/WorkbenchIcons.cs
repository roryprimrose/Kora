using Avalonia.Media;

namespace Kora.Controls;

internal static class WorkbenchIcons
{
    public static Geometry Logs { get; } = Geometry.Parse(
        "M 4,4 L 20,4 L 20,20 L 4,20 Z M 7,8 L 17,8 M 7,12 L 17,12 M 7,16 L 14,16");

    public static Geometry Settings { get; } = Geometry.Parse(
        "F0 M10,2.7 H14 L14.7,5.2 Q15.8,5.65 16.54,6.26 "
        + "L19.05,5.62 21.05,9.08 19.24,10.94 Q19.4,12 19.24,13.06 "
        + "L21.05,14.92 19.05,18.38 16.54,17.74 Q15.8,18.35 14.7,18.8 "
        + "L14,21.3 H10 L9.3,18.8 Q8.2,18.35 7.46,17.74 "
        + "L4.95,18.38 2.95,14.92 4.76,13.06 Q4.6,12 4.76,10.94 "
        + "L2.95,9.08 4.95,5.62 7.46,6.26 Q8.2,5.65 9.3,5.2 Z "
        + "M12,8.75 A3.25,3.25 0 1 0 12,15.25 A3.25,3.25 0 1 0 12,8.75 Z");
}
