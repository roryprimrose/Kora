using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Storage;

namespace Kora;

internal sealed class SessionLifecycleGroupConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count < 3 || values[0] is not SessionWorkspaceEntry entry
            || values[1] is not IReadOnlyList<SessionWorkspaceEntry> rows || values[2] is not SessionListFilter.All
            || rows.FirstOrDefault(row => row.Authority.IsActive == entry.Authority.IsActive) != entry)
        { return string.Empty; }
        return entry.Authority.IsActive ? "Active" : "Done";
    }
}
