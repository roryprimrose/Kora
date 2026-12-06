using Avalonia.Data.Converters;
using Avalonia.Media;

using Kora.Application.Presentation;

namespace Kora;

/// <summary>Maps an audio device icon to a 24x24 stroked outline glyph, shared by the microphone and speaker lists.</summary>
internal static class AudioDeviceIcons
{
    private static readonly Geometry Microphone = Geometry.Parse(
        "M 12,3 A 3,3 0 0 1 15,6 L 15,11 A 3,3 0 0 1 9,11 L 9,6 A 3,3 0 0 1 12,3 Z M 6,11 A 6,6 0 0 0 18,11 M 12,17 L 12,21 M 9,21 L 15,21");
    private static readonly Geometry Headset = Geometry.Parse(
        "M 4,15 L 4,12 A 8,8 0 0 1 20,12 L 20,15 M 4,13 L 7,13 L 7,19 L 4,19 Z M 20,13 L 17,13 L 17,19 L 20,19 Z M 18.5,19 C 18.5,21 16,21.5 13,21.5");
    private static readonly Geometry Webcam = Geometry.Parse(
        "M 12,2.5 A 7,7 0 1 0 12,16.5 A 7,7 0 1 0 12,2.5 Z M 12,7 A 2.5,2.5 0 1 0 12,12 A 2.5,2.5 0 1 0 12,7 Z M 12,16.5 L 12,19.5 M 7,21 L 17,21");
    private static readonly Geometry Computer = Geometry.Parse(
        "M 5,5 L 19,5 L 19,15 L 5,15 Z M 2,19 L 22,19 M 11,17 L 13,17");
    private static readonly Geometry Speaker = Geometry.Parse(
        "M 4,9 L 8,9 L 13,5 L 13,19 L 8,15 L 4,15 Z M 16,9.5 A 3.5,3.5 0 0 1 16,14.5 M 18.5,7 A 7,7 0 0 1 18.5,17");
    private static readonly Geometry Headphones = Geometry.Parse(
        "M 4,16 L 4,12 A 8,8 0 0 1 20,12 L 20,16 M 4,13 L 7,13 L 7,20 L 4,20 Z M 20,13 L 17,13 L 17,20 L 20,20 Z");
    private static readonly Geometry Display = Geometry.Parse(
        "M 3,4 L 21,4 L 21,16 L 3,16 Z M 12,16 L 12,20 M 8,20 L 16,20");

    public static IValueConverter Converter { get; } = new FuncValueConverter<AudioDeviceIcon, Geometry>(icon => icon switch
    {
        AudioDeviceIcon.Headset => Headset,
        AudioDeviceIcon.Webcam => Webcam,
        AudioDeviceIcon.Computer => Computer,
        AudioDeviceIcon.Speaker => Speaker,
        AudioDeviceIcon.Headphones => Headphones,
        AudioDeviceIcon.Display => Display,
        _ => Microphone,
    });
}
