using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Storage;

namespace Kora;

/// <summary>Values: the session row, the owning <see cref="SessionsViewModel"/>, then its attention revision.</summary>
internal sealed class SessionAttentionConverter : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count < 2 || values[0] is not SessionWorkspaceEntry entry || values[1] is not SessionsViewModel model)
        { return parameter is "Row" ? null : false; }
        return parameter is "Row" ? model.ProjectSessionRow(entry) : model.NeedsAttention(entry.Authority.SessionId);
    }
}
