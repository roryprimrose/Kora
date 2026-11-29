using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora;

/// <summary>Selects the thumbnails retained for one conversation message's exact request.</summary>
internal sealed class ScreenshotThumbnailsConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Count == 2 && values[0] is ConversationMessage message
            && values[1] is IReadOnlyDictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>> thumbnails
            && thumbnails.TryGetValue(message.Request.RequestId, out var retained)
            ? retained : Array.Empty<ScreenshotThumbnail>();
}
