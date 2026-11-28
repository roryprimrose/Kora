using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Storage;

namespace Kora;

/// <summary>Values: the session row, the owning <see cref="SessionsViewModel"/>, then its attention revision.</summary>
internal sealed class SessionAttentionConverter : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count >= 2 && values[0] is SessionWorkspaceEntry entry && values[1] is SessionsViewModel model
        && model.NeedsAttention(entry.Authority.SessionId);
}
