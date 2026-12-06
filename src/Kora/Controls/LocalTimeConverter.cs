using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Application.Presentation;

namespace Kora.Controls;

/// <summary>Shows a bound UTC <see cref="DateTimeOffset"/> as local time; use the binding's StringFormat only for wording.</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public static LocalTimeConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        DateTimeOffset instant => LocalTimeDisplay.Format(instant),
        null => null,
        _ => throw new InvalidOperationException("Only recorded DateTimeOffset values can be shown as local time."),
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Local time display is read-only.");
}
