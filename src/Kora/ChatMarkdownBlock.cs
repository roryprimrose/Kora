using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using Kora.Core.Conversation;
using Kora.Core.Presentation;

namespace Kora;

internal sealed class ChatMarkdownBlock : StackPanel
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<ChatMarkdownBlock, string?>(nameof(Markdown));
    public static readonly StyledProperty<ChatMarkdownKind> KindProperty =
        AvaloniaProperty.Register<ChatMarkdownBlock, ChatMarkdownKind>(nameof(Kind));

    public ChatMarkdownKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != MarkdownProperty && change.Property != KindProperty && change.Property != IsVisibleProperty) { return; }
        Children.Clear();
        if (!IsVisible || Markdown is not { Length: > 0 } markdown) { return; }
        if (Kind == ChatMarkdownKind.Preview && ConversationText.Measure(markdown) is { IsSaveShapeValid: false } size)
        {
            Children.Add(new TextBlock
            {
                Text = size.IsWellFormed && !size.IsWithinLimits
                    ? $"To preview this message, shorten it to {ConversationText.MaximumUtf16Characters} characters or fewer."
                    : "To preview this message, remove unsupported characters from the text.",
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        var text = Kind is ChatMarkdownKind.Answer or ChatMarkdownKind.CompactAnswer
            ? AnswerPresentation.Transcript(markdown) : markdown;
        Children.AddRange(MarkdownDocumentRenderer.RenderChat(text, Kind));
    }
}
