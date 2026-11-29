using Avalonia;
using Avalonia.Controls;

using Kora.Core.Presentation;

namespace Kora;

/// <summary>Renders one retained assistant answer in full inside the chat transcript.</summary>
internal sealed class ChatMarkdownBlock : StackPanel
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<ChatMarkdownBlock, string?>(nameof(Markdown));

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != MarkdownProperty) { return; }
        Children.Clear();
        if (Markdown is { Length: > 0 } markdown)
        {
            Children.AddRange(MarkdownDocumentRenderer.RenderChat(AnswerPresentation.Transcript(markdown)));
        }
    }
}
