using System.Collections;
using System.Globalization;

using Avalonia.Data.Converters;

namespace Kora;

internal sealed class NonEmptyCollectionConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ICollection { Count: > 0 };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Visibility cannot change a presented collection.");
}
