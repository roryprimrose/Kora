using System.Runtime.InteropServices;

namespace Kora.Core.Screen;

/// <summary>A rectangle in virtual-desktop physical pixels.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ScreenRectangle(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public int CenterX => X + Width / 2;
    public int CenterY => Y + Height / 2;
}
