using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Conversation;

namespace Kora;

/// <summary>Selects the Kora replies sent after one exact conversation message, in timeline order.</summary>
internal sealed class KoraEntriesAfterConverter : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count == 2 && values[0] is ConversationMessage message && values[1] is IReadOnlyList<KoraConversationEntry> entries
            ? entries.Where(entry => entry.Request.SessionId == message.Request.SessionId
                && entry.AfterMessageSequence == message.Sequence).ToArray()
            : Array.Empty<KoraConversationEntry>();
}
