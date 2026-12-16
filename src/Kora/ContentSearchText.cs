using System.ComponentModel;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.VisualTree;

using Kora.Core.Conversation;

namespace Kora;

internal sealed class ContentSearchText : TextBlock
{
    public static readonly StyledProperty<string?> SourceProperty =
        AvaloniaProperty.Register<ContentSearchText, string?>(nameof(Source));
    public static readonly StyledProperty<SessionsViewModel?> WorkspaceProperty =
        AvaloniaProperty.Register<ContentSearchText, SessionsViewModel?>(nameof(Workspace));
    private SessionsViewModel? observed;
    private bool attached;
    private SessionsViewModel.ContentOccurrence? rendered;
    public string? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public SessionsViewModel? Workspace { get => GetValue(WorkspaceProperty); set => SetValue(WorkspaceProperty, value); }
    public SessionsViewModel.ContentField Field { get; set; }
    public string OriginalName { get; set; } = string.Empty;
    internal SessionsViewModel.ContentOccurrence? CurrentMatch => rendered;

    public ContentSearchText()
    {
        IsVisible = false;
        Focusable = true;
        TextWrapping = TextWrapping.Wrap;
        ContextMenu = null;
        DataContextChanged += (_, _) => Refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        attached = true;
        Observe();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        attached = false;
        Observe();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WorkspaceProperty) { Observe(); }
        else if (change.Property == SourceProperty) { Refresh(); }
    }

    private void Observe()
    {
        if (observed is not null) { observed.PropertyChanged -= Changed; }
        observed = attached ? Workspace : null;
        if (observed is not null) { observed.PropertyChanged += Changed; }
        Refresh();
    }

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(SessionsViewModel.SelectedContentOccurrence) or nameof(SessionsViewModel.CanRead)
            or nameof(SessionsViewModel.ContentQuery)) { Refresh(); }
    }

    private void Refresh()
    {
        var candidate = observed?.SelectedContentOccurrence;
        var match = attached && observed?.CanPresentDetails == true && candidate is not null && candidate.Field == Field
            && (DataContext is ConversationMessage message && message == candidate.Message
                || DataContext is KoraConversationEntry command && command == candidate.Command)
            && string.Equals(Source, candidate.Text, StringComparison.Ordinal) ? candidate : null;
        if (this.GetVisualParent() is Panel panel && panel.Children.FirstOrDefault(control =>
                string.Equals(control.Name, OriginalName, StringComparison.Ordinal)) is { } original)
        {
            original.IsVisible = match is null && (Field != SessionsViewModel.ContentField.Reply || !string.IsNullOrEmpty(Source));
        }
        if (ReferenceEquals(rendered, match)) { return; }
        rendered = match;
        Inlines?.Clear();
        Text = null;
        IsVisible = match is not null;
        if (match is null)
        {
            AutomationProperties.SetName(this, string.Empty);
            if (IsFocused) { TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null); }
            return;
        }
        var source = match.Text;
        var span = match.Span;
        Inlines ??= new InlineCollection();
        Inlines.Add(new Run(source[..span.Start]));
        Inlines.Add(new Run(source.Substring(span.Start, span.Length)) { Background = Brushes.Gold, Foreground = Brushes.Black });
        Inlines.Add(new Run(source[(span.Start + span.Length)..]));
        AutomationProperties.SetName(this, $"{observed!.ContentMatchPosition}. {Field}: {source}");
    }
}
