using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Storage;

namespace Kora;

internal sealed class SessionSearchChoiceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        SessionListSearchKind.NameSubstring => "Name contains",
        SessionListSearchKind.ExactName => "Exact name",
        SessionListSearchKind.ExactId => "Session ID",
        SessionListSearchKind.Browse => "Browse all",
        SessionNameAvailability.Any => "All conversations",
        SessionNameAvailability.Named => "Named only",
        SessionNameAvailability.Unnamed => "Unnamed only",
        SessionListPageOrder.Source => "Original order",
        SessionListPageOrder.NameAscending => "This page: A to Z",
        SessionListPageOrder.NameDescending => "This page: Z to A",
        null => string.Empty,
        _ => throw new ArgumentException("Unknown session search choice.", nameof(value)),
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
