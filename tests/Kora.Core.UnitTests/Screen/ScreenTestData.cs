using System.Collections.Immutable;
using Kora.Core.Screen;

namespace Kora.Core.UnitTests.Screen;

internal static class ScreenTestData
{
    public static ImmutableArray<byte> Png(byte marker = 0) =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, marker];

    public static CapturedScreenImage Image(string label = "Display 1", int width = 100, int height = 50, byte marker = 0) =>
        new(label, width, height, Png(marker));

    public static DisplayMonitor Monitor(int number, int x, int y = 0, bool primary = false, int width = 1920, int height = 1080) =>
        new(number, $@"\\.\DISPLAY{number}", new(x, y, width, height), primary, 100, 0);
}
