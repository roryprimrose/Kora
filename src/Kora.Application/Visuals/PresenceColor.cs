using System.Runtime.InteropServices;

namespace Kora.Application.Visuals;

[StructLayout(LayoutKind.Auto)]
public readonly record struct PresenceColor(byte Red, byte Green, byte Blue)
{
    public PresenceColor ForTheme(bool isLightTheme) => isLightTheme
        ? new((byte)Math.Round(Red * 0.55), (byte)Math.Round(Green * 0.55), (byte)Math.Round(Blue * 0.55))
        : this;
}