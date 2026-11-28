namespace Kora.Core.Tools;

public sealed record MonitorObservation(int Number, string Label, bool Primary, int X, int Y, int Width, int Height,
    int ScalePercent, int OrientationDegrees);
