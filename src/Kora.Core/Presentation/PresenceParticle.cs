using System.Runtime.InteropServices;

namespace Kora.Core.Presentation;

/// <summary>A projected presence dot in device-independent coordinates.</summary>
/// <param name="X">Horizontal centre.</param>
/// <param name="Y">Vertical centre.</param>
/// <param name="Radius">Radius, independent of speech spread.</param>
/// <param name="Depth">Opacity level, from zero (farthest) to <see cref="MaximumDepth"/> (nearest).</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct PresenceParticle(double X, double Y, double Radius, int Depth)
{
    /// <summary>The nearest opacity level. Levels are fine enough that a moving dot fades without visible steps.</summary>
    public const int MaximumDepth = 31;

    /// <summary>The number of distinct opacity levels.</summary>
    public const int DepthLevels = MaximumDepth + 1;

    private const double FarthestAlpha = 70;
    private const double NearestAlpha = 210;

    /// <summary>Gets the 8-bit alpha for a depth level at the presence's current overall opacity.</summary>
    public static byte GetAlpha(int depth, double opacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(depth, MaximumDepth);
        if (!double.IsFinite(opacity) || opacity is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "Presence opacity must be from zero to one.");
        }
        return (byte)Math.Round((FarthestAlpha + depth * (NearestAlpha - FarthestAlpha) / MaximumDepth) * opacity);
    }
}