using Avalonia.Data.Converters;

namespace Kora;

internal static class AttachmentCatalogueModeLabel
{
    public static IValueConverter Converter { get; } = new FuncValueConverter<AttachmentCatalogueMode, string>(Describe);

    internal static string Describe(AttachmentCatalogueMode mode) => mode switch
    {
        AttachmentCatalogueMode.Browse => "All conversations",
        AttachmentCatalogueMode.ExactId => "One session ID",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown attachment search mode."),
    };
}
