using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Presentation;

namespace Kora;

internal sealed class ChatMarkdownBlock : StackPanel
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<ChatMarkdownBlock, string?>(nameof(Markdown));
    public static readonly StyledProperty<ChatMarkdownKind> KindProperty =
        AvaloniaProperty.Register<ChatMarkdownBlock, ChatMarkdownKind>(nameof(Kind));
    /// <summary>App text size for chat inside a container; inherited so newly rendered messages use the current value.</summary>
    public static readonly AttachedProperty<int> TextScalePercentProperty =
        AvaloniaProperty.RegisterAttached<ChatMarkdownBlock, Control, int>("TextScalePercent",
            ReaderTextScaleSettings.DefaultPercent, inherits: true,
            validate: percent => percent is >= ReaderTextScaleSettings.MinimumPercent and <= ReaderTextScaleSettings.MaximumPercent);

    public static int GetTextScalePercent(Control control) => control.GetValue(TextScalePercentProperty);
    public static void SetTextScalePercent(Control control, int percent) => control.SetValue(TextScalePercentProperty, percent);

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
        if (change.Property != MarkdownProperty && change.Property != KindProperty && change.Property != IsVisibleProperty
            && change.Property != TextScalePercentProperty) { return; }
        foreach (var child in Children)
        {
            if (child is ScrollViewer { Content: ChatMarkdownTable table }) { table.Retire(); }
        }
        Children.Clear();
        if (!IsVisible || Markdown is not { Length: > 0 } markdown) { return; }
        if (Kind == ChatMarkdownKind.Preview && ConversationText.Measure(markdown) is { IsSubmissionShapeValid: false } size)
        {
            if (size.IsWhiteSpace) { return; }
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
        Children.AddRange(MarkdownDocumentRenderer.RenderChat(text, Kind, GetTextScalePercent(this)));
    }
}
