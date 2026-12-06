using Avalonia.Data.Converters;
using Avalonia.Media;

using Kora.Core.Voice;

namespace Kora;

/// <summary>Maps a microphone kind to a 24x24 stroked outline glyph.</summary>
internal static class MicrophoneKindIcons
{
    private static readonly Geometry Microphone = Geometry.Parse(
        "M 12,3 A 3,3 0 0 1 15,6 L 15,11 A 3,3 0 0 1 9,11 L 9,6 A 3,3 0 0 1 12,3 Z M 6,11 A 6,6 0 0 0 18,11 M 12,17 L 12,21 M 9,21 L 15,21");
    private static readonly Geometry Headset = Geometry.Parse(
        "M 4,15 L 4,12 A 8,8 0 0 1 20,12 L 20,15 M 4,13 L 7,13 L 7,19 L 4,19 Z M 20,13 L 17,13 L 17,19 L 20,19 Z M 18.5,19 C 18.5,21 16,21.5 13,21.5");
    private static readonly Geometry Webcam = Geometry.Parse(
        "M 12,2.5 A 7,7 0 1 0 12,16.5 A 7,7 0 1 0 12,2.5 Z M 12,7 A 2.5,2.5 0 1 0 12,12 A 2.5,2.5 0 1 0 12,7 Z M 12,16.5 L 12,19.5 M 7,21 L 17,21");
    private static readonly Geometry BuiltIn = Geometry.Parse(
        "M 5,5 L 19,5 L 19,15 L 5,15 Z M 2,19 L 22,19 M 11,17 L 13,17");

    public static IValueConverter Converter { get; } = new FuncValueConverter<MicrophoneKind, Geometry>(kind => kind switch
    {
        MicrophoneKind.Headset => Headset,
        MicrophoneKind.Webcam => Webcam,
        MicrophoneKind.BuiltIn => BuiltIn,
        _ => Microphone,
    });
}
